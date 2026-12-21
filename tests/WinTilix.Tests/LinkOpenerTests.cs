using Microsoft.Win32;
using WinTilix.Links;
using Xunit;

namespace WinTilix.Tests;

public class LinkOpenerTests
{
    private const string ChromeUnderProgramFiles = @"C:\Program Files\Google\Chrome\Application\chrome.exe";

    [Theory]
    [InlineData("https://claude.ai/code/session_123")]
    [InlineData("http://example.com/")]
    [InlineData("HTTPS://Example.com/path?a=1&b=2")]
    public void Accepts_absolute_http_and_https_links(string text)
    {
        Assert.True(LinkAddress.TryParse(text, out var address));
        Assert.True(address.IsAbsoluteUri);
    }

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("file:///C:/Windows/System32/calc.exe")]
    [InlineData("ms-settings:privacy")]
    [InlineData("/relative/path")]
    [InlineData("relative/path")]
    [InlineData("ftp://example.com/file")]
    [InlineData("about:blank")]
    [InlineData("")]
    [InlineData(null)]
    public void Refuses_other_schemes_and_relative_links(string? text)
    {
        Assert.False(LinkAddress.TryParse(text, out _));
    }

    [Fact]
    public void Prefers_the_machine_app_path_registration()
    {
        var registered = @"D:\Apps\Chrome\chrome.exe";
        var locator = new ChromeLocator(
            hive => hive == RegistryHive.LocalMachine ? $"\"{registered}\"" : null,
            path => path == registered || path == ChromeUnderProgramFiles,
            [@"C:\Program Files"]);

        Assert.Equal(registered, locator.Find());
    }

    [Fact]
    public void Uses_the_user_app_path_when_the_machine_one_is_missing_or_stale()
    {
        var userChrome = @"C:\Users\someone\AppData\Local\Google\Chrome\Application\chrome.exe";
        var locator = new ChromeLocator(
            hive => hive == RegistryHive.LocalMachine ? @"C:\Gone\chrome.exe" : userChrome,
            path => path == userChrome,
            [@"C:\Program Files"]);

        Assert.Equal(userChrome, locator.Find());
    }

    [Fact]
    public void Falls_back_to_the_install_folders_in_order()
    {
        var locator = new ChromeLocator(
            _ => null,
            path => path == ChromeUnderProgramFiles,
            ["", @"C:\Program Files (x86)", @"C:\Program Files"]);

        Assert.Equal(ChromeUnderProgramFiles, locator.Find());
    }

    [Fact]
    public void Finds_nothing_when_chrome_is_not_installed()
    {
        var locator = new ChromeLocator(_ => null, _ => false, [@"C:\Program Files"]);

        Assert.Null(locator.Find());
    }

    [Theory]
    [InlineData("https://example.com/a b")]
    [InlineData("https://example.com/?q=\"quoted\" --disable-web-security")]
    [InlineData("https://example.com/?a=1&b=2|calc")]
    public void Passes_the_link_to_chrome_as_one_argument_without_a_shell(string text)
    {
        Assert.True(LinkAddress.TryParse(text, out var address));

        var start = BrowserStartInfo.ForChrome(ChromeUnderProgramFiles, address);

        Assert.Equal(ChromeUnderProgramFiles, start.FileName);
        Assert.False(start.UseShellExecute);
        Assert.Equal("", start.Arguments);
        Assert.Equal(address.AbsoluteUri, Assert.Single(start.ArgumentList));
    }

    [Fact]
    public void Opens_the_default_browser_through_the_shell_without_chrome()
    {
        Assert.True(LinkAddress.TryParse("https://example.com/x", out var address));

        var start = BrowserStartInfo.ForDefaultBrowser(address);

        Assert.True(start.UseShellExecute);
        Assert.Equal("https://example.com/x", start.FileName);
        Assert.Empty(start.ArgumentList);
    }

    [Fact]
    public void Opens_the_same_link_once_per_click()
    {
        var filter = new RepeatedLinkFilter(TimeSpan.FromSeconds(1));
        var now = new DateTime(2026, 12, 21, 9, 0, 0, DateTimeKind.Utc);
        var first = new Uri("https://example.com/a");

        Assert.True(filter.ShouldOpen(first, now));
        Assert.False(filter.ShouldOpen(first, now.AddMilliseconds(200)));
        Assert.True(filter.ShouldOpen(new Uri("https://example.com/b"), now.AddMilliseconds(300)));
        Assert.True(filter.ShouldOpen(first, now.AddSeconds(2)));
    }
}
