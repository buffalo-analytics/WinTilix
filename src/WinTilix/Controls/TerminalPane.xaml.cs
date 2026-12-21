using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using WinTilix.Agents;
using WinTilix.Diagnostics;
using WinTilix.Links;
using WinTilix.Session;
using WinTilix.Terminal;

namespace WinTilix.Controls;

public partial class TerminalPane : UserControl, ISyncTarget
{
    private static readonly SolidColorBrush WaitingBrush = CreateFrozenBrush(0xd3, 0x2f, 0x2f);

    private readonly SessionHub _hub;
    private bool _isSsh;
    private ConPtySession? _session;
    private bool _participateInSync = true;
    private bool _webReady;
    private bool _webviewHooked;
    private bool _selectorReady;
    private int _cols = 80;
    private int _rows = 24;
    private int _sessionGeneration;
    private SshHealth _sshHealth = SshHealth.Connecting;
    private string _sshOutputTail = "";
    private readonly DispatcherTimer _agentTimer;
    private readonly IReadOnlyDictionary<string, string?>? _environment;
    private readonly PaneCompactor _compactor;
    private bool _agentRefreshing;

    public string PaneId { get; } = Guid.NewGuid().ToString("N");

    /// <summary>The pane's root process (its PtyHost); a <c>wintilix</c> caller must descend from it.</summary>
    public int? SessionProcessId => _session?.ProcessId;

    /// <summary>Whether <c>wintilix compact</c> from this pane is honoured. Off for plain shells.</summary>
    public bool AutoCompact
    {
        get => _compactor.AutoCompact;
        set => _compactor.AutoCompact = value;
    }

    /// <summary>Raised with a short note when a compact is queued, sent or dropped.</summary>
    public event Action<TerminalPane, string>? CompactStatusChanged;

    public string CommandLine { get; private set; }
    public string Title { get; private set; }

    public bool ParticipateInSync
    {
        get => _participateInSync;
        set
        {
            _participateInSync = value;
            UpdateSyncChrome();
        }
    }

    public event Action<TerminalPane, Orientation>? SplitRequested;
    public event Action<TerminalPane>? CloseRequested;
    public event Action<TerminalPane>? Activated;

    /// <summary>Raised when this pane's agent starts or stops waiting for the user.</summary>
    public event Action<TerminalPane>? AgentWaitingChanged;

    /// <summary>The agent found by the last lookup (refreshed by the pane's own agent timer).</summary>
    public AgentInfo? Agent { get; private set; }

    /// <param name="environment">Variables for the pane's processes, e.g. the wintilix command on PATH.</param>
    public TerminalPane(
        SessionHub hub, string commandLine, string title, IReadOnlyDictionary<string, string?>? environment = null)
    {
        InitializeComponent();
        _hub = hub;
        _environment = environment;
        _compactor = new PaneCompactor(() => _session);
        _compactor.NoteChanged += note =>
        {
            UpdateAgentBadge(Agent);
            CompactStatusChanged?.Invoke(this, note);
        };
        _isSsh = ShellResolver.IsSshCommand(commandLine);
        CommandLine = commandLine;
        Title = title;
        RefreshSessionChoices();
        Loaded += OnLoaded;
        SizeChanged += (_, _) => RequestTerminalFit();
        GotFocus += (_, _) => Activated?.Invoke(this);
        PreviewMouseDown += (_, _) => Activated?.Invoke(this);
        _hub.Register(this);
        _hub.SyncModeChanged += UpdateSyncChrome;
        if (_isSsh)
        {
            ConnectionHealthBadge.Visibility = Visibility.Visible;
            SetSshHealth(SshHealth.Connecting);
        }
        UpdateSyncChrome();

        _agentTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        _agentTimer.Tick += async (_, _) => await RefreshAgentAsync();
        _agentTimer.Start();
    }

    // Shows which Claude Code agent (e.g. davidp-12) runs in this pane, coloured by its role.
    private async Task RefreshAgentAsync()
    {
        var session = _session;
        if (session is null || _agentRefreshing)
        {
            return;
        }

        _agentRefreshing = true;
        try
        {
            var agent = await Task.Run(() => AgentLocator.Find(session.ProcessId));
            ApplyAgent(agent);
            await _compactor.ObserveAsync(agent?.Status);
        }
        catch (Exception ex)
        {
            DebugLog.Error("Agent lookup failed", ex);
        }
        finally
        {
            _agentRefreshing = false;
        }
    }

    private void ApplyAgent(AgentInfo? agent)
    {
        var wasWaiting = Agent?.IsWaiting == true;
        Agent = agent;
        UpdateAgentBadge(agent);
        if (wasWaiting != (agent?.IsWaiting == true))
        {
            AgentWaitingChanged?.Invoke(this);
        }
    }

    private void UpdateAgentBadge(AgentInfo? agent)
    {
        if (agent is null)
        {
            AgentBadge.Visibility = Visibility.Collapsed;
            TitleBar.BorderBrush = Brushes.Transparent;
            return;
        }

        var color = (Color)ColorConverter.ConvertFromString(AgentRoleCatalog.ColorHex(agent.Kind));
        var label = agent.Role is { Length: > 0 }
            ? $"{agent.Name} · {agent.Kind.ToString().ToLowerInvariant()}"
            : agent.Name;
        var tooltip = $"{agent.Name}\n{agent.Role ?? "no role set in agent-roles.json"}\nstatus: {agent.Status ?? "unknown"}";
        if (_compactor.Note is { } compactNote)
        {
            tooltip += $"\n{compactNote}";
        }
        if (agent.IsWaiting)
        {
            AgentBadgeText.Text = $"! {label} · needs you";
            AgentBadgeText.Foreground = Brushes.White;
            AgentBadge.Background = WaitingBrush;
            AgentBadge.ToolTip = $"{tooltip}\nwaiting for: {agent.WaitingFor ?? "you"}";
            TitleBar.BorderBrush = WaitingBrush;
        }
        else
        {
            var dot = agent.Status == "busy" ? "●" : "○";
            AgentBadgeText.Text = $"{dot} {label}";
            AgentBadgeText.Foreground = new SolidColorBrush(color);
            AgentBadge.Background = new SolidColorBrush(Color.FromArgb(0x33, color.R, color.G, color.B));
            AgentBadge.ToolTip = tooltip;
            TitleBar.BorderBrush = new SolidColorBrush(color);
        }

        AgentBadge.Visibility = Visibility.Visible;
    }

    private static SolidColorBrush CreateFrozenBrush(byte red, byte green, byte blue)
    {
        var brush = new SolidColorBrush(Color.FromRgb(red, green, blue));
        brush.Freeze();
        return brush;
    }

    private async void EditAgentColors_Click(object sender, RoutedEventArgs e)
    {
        if (new AgentColorsWindow { Owner = Window.GetWindow(this) }.ShowDialog() == true)
        {
            await RefreshAgentAsync();
        }
    }

    private async void CompactNow_Click(object sender, RoutedEventArgs e) => await _compactor.SendNowAsync();

    /// <summary>Queues a compact for this pane's agent; null when auto-compact is off for it.</summary>
    public CompactRequestOutcome? RequestCompact() => _compactor.Request();

    public void ReceiveSyncedInput(string data) => _session?.Write(data);

    /// <summary>Types one line into the pane and submits it; Enter follows after a pause so Claude Code does not treat it as a paste.</summary>
    public async Task TypeLineAsync(string line)
    {
        var session = _session;
        if (session is null)
        {
            return;
        }

        session.Write(line);
        await Task.Delay(TimeSpan.FromMilliseconds(300));
        session.Write("\r");
    }

    /// <summary>
    /// Ask xterm to remeasure after the WPF tile size changes (close pane, splitter, window resize).
    /// WebView2 does not reliably raise window.resize for host-control-only size changes.
    /// </summary>
    public void RequestTerminalFit()
    {
        if (!_webReady || WebView.CoreWebView2 is null)
        {
            return;
        }

        Dispatcher.BeginInvoke(
            () =>
            {
                if (!_webReady || WebView.CoreWebView2 is null)
                {
                    return;
                }

                WebView.CoreWebView2.PostWebMessageAsJson(
                    JsonSerializer.Serialize(new { type = "fit" }));
            },
            DispatcherPriority.Loaded);
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_webviewHooked && WebView.CoreWebView2 is not null)
        {
            return;
        }

        try
        {
            await WebViewEnvironment.InitializeAsync(WebView);
        }
        catch (Exception ex)
        {
            DebugLog.Error("WebView2 failed to initialize", ex);
            WebViewEnvironment.ShowFailureOnce(ex);
            return;
        }

        if (_webviewHooked)
        {
            return;
        }

        _webviewHooked = true;
        var webRoot = Path.Combine(AppContext.BaseDirectory, "Web");
        var core = WebView.CoreWebView2 ?? throw new InvalidOperationException("WebView2 failed to initialize.");
        core.SetVirtualHostNameToFolderMapping(
            "wintilix.assets",
            webRoot,
            CoreWebView2HostResourceAccessKind.Allow);
        core.Settings.AreDefaultContextMenusEnabled = false;
        core.Settings.AreDevToolsEnabled = false;
        core.WebMessageReceived += OnWebMessage;
        core.NewWindowRequested += OnNewWindowRequested;
        core.NavigationStarting += OnNavigationStarting;
        core.Navigate(TerminalPageAddress);
    }

    private const string TerminalPageAddress = "https://wintilix.assets/terminal.html";

    // Links never get a WebView2 popup window; the real browser opens them instead.
    private static void OnNewWindowRequested(object? sender, CoreWebView2NewWindowRequestedEventArgs e)
    {
        e.Handled = true;
        LinkOpener.Shared.Open(e.Uri);
    }

    // The pane only ever shows the terminal page; any other top-level navigation goes to the browser.
    private static void OnNavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs e)
    {
        if (e.Uri.StartsWith(TerminalPageAddress, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        e.Cancel = true;
        LinkOpener.Shared.Open(e.Uri);
    }

    private void OnWebMessage(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        JsonElement msg;
        try
        {
            var raw = e.TryGetWebMessageAsString();
            msg = JsonDocument.Parse(string.IsNullOrWhiteSpace(raw) ? e.WebMessageAsJson : raw).RootElement;
        }
        catch
        {
            return;
        }

        var type = msg.GetProperty("type").GetString();
        switch (type)
        {
            case "ready":
                _webReady = true;
                _cols = msg.TryGetProperty("cols", out var c) ? c.GetInt32() : 80;
                _rows = msg.TryGetProperty("rows", out var r) ? r.GetInt32() : 24;
                StartSession(_cols, _rows);
                break;
            case "input":
                if (!IsHitTestVisible)
                {
                    break;
                }

                var data = msg.GetProperty("data").GetString() ?? "";
                _session?.Write(data);
                _hub.BroadcastInput(PaneId, data);
                Activated?.Invoke(this);
                break;
            case "resize":
                _cols = msg.GetProperty("cols").GetInt32();
                _rows = msg.GetProperty("rows").GetInt32();
                _session?.Resize(_cols, _rows);
                break;
            case "command":
                HandleCommand(msg.GetProperty("name").GetString());
                break;
            case "copy":
                var copyText = msg.GetProperty("data").GetString() ?? "";
                if (copyText.Length > 0)
                {
                    Dispatcher.BeginInvoke(() => TrySetClipboardText(copyText));
                }
                break;
            case "paste-request":
                Dispatcher.BeginInvoke(PasteFromClipboard);
                break;
            case "open-link":
                if (msg.TryGetProperty("url", out var url) && url.ValueKind == JsonValueKind.String)
                {
                    LinkOpener.Shared.Open(url.GetString());
                }
                break;
        }
    }

    private void PasteFromClipboard()
    {
        try
        {
            if (WebView.CoreWebView2 is null || !Clipboard.ContainsText())
            {
                return;
            }

            var text = Clipboard.GetText();
            if (string.IsNullOrEmpty(text))
            {
                return;
            }

            // Normalize Windows newlines so shells receive the same paste as on Linux terminals.
            text = text.Replace("\r\n", "\n").Replace('\r', '\n');
            WebView.CoreWebView2.PostWebMessageAsJson(
                JsonSerializer.Serialize(new { type = "paste", data = text }));
            Activated?.Invoke(this);
        }
        catch
        {
            // Windows clipboard access can briefly fail when another process owns it.
        }
    }

    private static void TrySetClipboardText(string text)
    {
        try
        {
            Clipboard.SetText(text);
        }
        catch
        {
            // The next selection change or Ctrl+Shift+C provides a clean retry.
        }
    }

    private void HandleCommand(string? name)
    {
        switch (name)
        {
            case "split-right":
                SplitRequested?.Invoke(this, Orientation.Horizontal);
                break;
            case "split-down":
                SplitRequested?.Invoke(this, Orientation.Vertical);
                break;
            case "close":
                CloseRequested?.Invoke(this);
                break;
            case "toggle-sync":
                _hub.SessionSyncEnabled = !_hub.SessionSyncEnabled;
                break;
        }
    }

    private void StartSession(int cols, int rows)
    {
        if (_session != null)
        {
            return;
        }

        try
        {
            SetSshHealth(SshHealth.Connecting);
            var generation = ++_sessionGeneration;
            var session = ConPtySession.Start(
                CommandLine,
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                cols,
                rows,
                bytes => OnOutput(generation, bytes),
                _environment);
            _session = session;
            session.Exited += () => Dispatcher.BeginInvoke(() =>
            {
                if (!ReferenceEquals(_session, session))
                {
                    return;
                }

                if (_isSsh)
                {
                    SwitchSession(ShellResolver.DefaultShellCommand(), "Shell");
                    return;
                }

                SessionSelector.ToolTip = $"{Title} (exited)";
            });
        }
        catch (Exception ex)
        {
            var returnToShell = _isSsh;
            SetSshHealth(SshHealth.Failed);
            DebugLog.Error($"Failed to start terminal '{Title}'", ex);
            MessageBox.Show(ex.Message, "Failed to start terminal", MessageBoxButton.OK, MessageBoxImage.Error);
            if (returnToShell)
            {
                SwitchSession(ShellResolver.DefaultShellCommand(), "Shell");
            }
        }
    }

    private void OnOutput(int generation, byte[] bytes)
    {
        if (generation != _sessionGeneration)
        {
            return;
        }

        if (_isSsh)
        {
            UpdateSshHealthFromOutput(Encoding.UTF8.GetString(bytes));
        }

        if (!_webReady)
        {
            return;
        }

        var payload = Convert.ToBase64String(bytes);
        Dispatcher.BeginInvoke(() =>
        {
            if (WebView.CoreWebView2 is null)
            {
                return;
            }

            var json = JsonSerializer.Serialize(new { type = "output", data = payload });
            WebView.CoreWebView2.PostWebMessageAsJson(json);
        });
    }

    private void SessionSelector_DropDownOpened(object sender, EventArgs e) =>
        RefreshSessionChoices();

    // Arrow keys on a closed selector would silently tear down the session and reconnect
    // elsewhere, so navigation keys only apply once the list has been opened deliberately.
    private void SessionSelector_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (SessionSelector.IsDropDownOpen)
        {
            return;
        }

        switch (e.Key)
        {
            case Key.Up:
            case Key.Down:
            case Key.Left:
            case Key.Right:
            case Key.PageUp:
            case Key.PageDown:
            case Key.Home:
            case Key.End:
                e.Handled = true;
                break;
        }
    }

    private void SessionSelector_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_selectorReady || SessionSelector.SelectedItem is not SessionChoice choice)
        {
            return;
        }

        var wantsShell = choice.Host is null;
        var alreadyOnHost = _isSsh && string.Equals(Title, choice.Host, StringComparison.OrdinalIgnoreCase);

        if (wantsShell && _isSsh)
        {
            SwitchSession(ShellResolver.DefaultShellCommand(), "Shell");
        }
        else if (!wantsShell && !alreadyOnHost)
        {
            SwitchSession(ShellResolver.SshCommand(choice.Host!), choice.Host!);
        }

        AutomationProperties.SetName(SessionSelector, choice.Label);
        FocusTerminal();
    }

    public void SetAcceptsInput(bool enabled)
    {
        IsHitTestVisible = enabled;
        WebView.IsEnabled = enabled;
        WebView.Focusable = enabled;
    }

    public void FocusTerminal()
    {
        // Close the dropdown first so Up/Down cannot change hosts, then move
        // keyboard focus into the terminal so typing goes to the shell.
        SessionSelector.IsDropDownOpen = false;
        Dispatcher.BeginInvoke(
            () =>
            {
                WebView.Focus();
                Keyboard.Focus(WebView);
                WebView.CoreWebView2?.PostWebMessageAsJson(
                    JsonSerializer.Serialize(new { type = "focus" }));
            },
            DispatcherPriority.Background);
    }

    private void RefreshSessionChoices()
    {
        var choices = new List<SessionChoice> { new("Shell", null) };
        choices.AddRange(SshConfigReader.ReadUserHosts()
            .Select(host => new SessionChoice($"SSH · {host}", host)));

        if (_isSsh && choices.All(choice =>
                !string.Equals(choice.Host, Title, StringComparison.OrdinalIgnoreCase)))
        {
            choices.Add(new SessionChoice($"SSH · {Title}", Title));
        }

        choices = choices
            .Take(1)
            .Concat(choices.Skip(1).OrderBy(choice => choice.Host, StringComparer.OrdinalIgnoreCase))
            .ToList();

        var selected = _isSsh
            ? choices.First(choice => string.Equals(choice.Host, Title, StringComparison.OrdinalIgnoreCase))
            : choices[0];

        _selectorReady = false;
        SessionSelector.ItemsSource = choices;
        SessionSelector.SelectedItem = selected;
        AutomationProperties.SetName(SessionSelector, selected.Label);
        _selectorReady = true;
    }

    private void SwitchSession(string commandLine, string title)
    {
        var previous = _session;
        _session = null;
        _compactor.Cancel();
        _sessionGeneration++;
        previous?.Dispose();

        CommandLine = commandLine;
        Title = title;
        _isSsh = ShellResolver.IsSshCommand(commandLine);
        _sshOutputTail = "";
        _sshHealth = SshHealth.Connecting;

        ConnectionHealthBadge.Visibility = _isSsh
            ? Visibility.Visible
            : Visibility.Collapsed;
        if (_isSsh)
        {
            SetSshHealth(SshHealth.Connecting);
        }

        SessionSelector.ToolTip = "Choose the local shell or an alias from ~/.ssh/config";
        RefreshSessionChoices();

        if (WebView.CoreWebView2 is not null)
        {
            WebView.CoreWebView2.PostWebMessageAsJson(
                JsonSerializer.Serialize(new { type = "clear" }));
        }

        StartSession(_cols, _rows);
        Activated?.Invoke(this);
    }

    private void UpdateSshHealthFromOutput(string output)
    {
        var visible = Regex.Replace(
            output,
            @"\x1B(?:\[[0-?]*[ -/]*[@-~]|\][^\a]*(?:\a|\x1B\\))",
            "");
        if (string.IsNullOrWhiteSpace(visible))
        {
            return;
        }

        _sshOutputTail = (_sshOutputTail + visible)[^Math.Min(512, _sshOutputTail.Length + visible.Length)..];

        if (ContainsAny(
                _sshOutputTail,
                "connection refused",
                "connection timed out",
                "connection reset",
                "connection closed",
                "could not resolve hostname",
                "no route to host",
                "kex_exchange_identification"))
        {
            SetSshHealth(SshHealth.Failed);
            return;
        }

        if (_sshHealth != SshHealth.Connected &&
            ContainsAny(_sshOutputTail, "host key verification failed", "permission denied"))
        {
            SetSshHealth(SshHealth.Failed);
            return;
        }

        if (ContainsAny(_sshOutputTail, "password:", "passphrase", "authenticity of host"))
        {
            SetSshHealth(SshHealth.Authenticating);
            return;
        }

        SetSshHealth(SshHealth.Connected);
    }

    private static bool ContainsAny(string value, params string[] needles) =>
        needles.Any(needle => value.Contains(needle, StringComparison.OrdinalIgnoreCase));

    private void SetSshHealth(SshHealth health)
    {
        if (!_isSsh)
        {
            return;
        }

        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(() => SetSshHealth(health));
            return;
        }

        var (text, foreground, background, tooltip) = health switch
        {
            SshHealth.Connecting => ("● Connecting", "#FFD166", "#4A3D1D", "Starting SSH and waiting for remote output"),
            SshHealth.Authenticating => ("● Authenticating", "#FFD166", "#4A3D1D", "SSH is waiting for authentication"),
            SshHealth.Connected => ("● Connected", "#7EE787", "#193C25", "SSH process is active and remote output was received"),
            SshHealth.Disconnected => ("● Disconnected", "#FF8A8A", "#4A2020", "The SSH process exited"),
            _ => ("● Connection error", "#FF8A8A", "#4A2020", "SSH reported a connection or authentication error")
        };

        ConnectionHealthText.Text = text;
        _sshHealth = health;
        ConnectionHealthText.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(foreground));
        ConnectionHealthBadge.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(background));
        ConnectionHealthBadge.ToolTip = tooltip;
    }

    private void UpdateSyncChrome()
    {
        var sessionOn = _hub.SessionSyncEnabled;
        SyncButton.Visibility = sessionOn ? Visibility.Visible : Visibility.Collapsed;
        SyncButton.Opacity = ParticipateInSync ? 1 : 0.35;
        TitleBar.Background = new SolidColorBrush(
            sessionOn && ParticipateInSync
                ? Color.FromRgb(0x1f, 0x3a, 0x38)
                : Color.FromRgb(0x25, 0x25, 0x25));
    }

    private void SyncButton_Click(object sender, RoutedEventArgs e)
    {
        ParticipateInSync = !ParticipateInSync;
    }

    private void SplitRight_Click(object sender, RoutedEventArgs e) => SplitRequested?.Invoke(this, Orientation.Horizontal);

    private void SplitDown_Click(object sender, RoutedEventArgs e) => SplitRequested?.Invoke(this, Orientation.Vertical);

    private void Close_Click(object sender, RoutedEventArgs e) => CloseRequested?.Invoke(this);

    public void DisposeSession()
    {
        _hub.Unregister(this);
        _hub.SyncModeChanged -= UpdateSyncChrome;
        _agentTimer.Stop();
        _compactor.Cancel();
        _session?.Dispose();
        _session = null;
    }

    private enum SshHealth
    {
        Connecting,
        Authenticating,
        Connected,
        Disconnected,
        Failed
    }

    private sealed record SessionChoice(string Label, string? Host);
}
