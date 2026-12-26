using System.Diagnostics;
using System.Net;
using Alias.Core.AspNetCore.Web;
using Alias.Crm.IntegrationTests.Auth;
using Alias.Crm.IntegrationTests.Database;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Alias.Crm.IntegrationTests.Web;

/// <summary>
/// T09a: the web build is checked and read once, at start-up. The refusals run the start-up validator directly and once as a
/// real process, not through <see cref="CrmHost"/>: its factory may report a refused start as ObjectDisposedException when
/// the entry point has already ended.
/// </summary>
public sealed class WebAppStartTests
{
    private readonly PostgresFixture _db;

    public WebAppStartTests(PostgresFixture db)
    {
        _db = db;
    }

    [Theory(DisplayName = "T09a the host refuses to start with a web build path that is not a complete build, and names the setting")]
    [InlineData("missing-folder", null, "does not exist")]
    [InlineData(null, "index.html", "index.html")]
    [InlineData(null, "assets/" + WebBuild.Script, WebBuild.Script)]
    public void IncompleteBuildRefusesTheStart(string? folder, string? deleted, string reason)
    {
        using var build = new WebBuild();
        if (deleted is not null)
        {
            build.Delete(deleted);
        }

        AssertRefused(folder is null ? build.Path : Path.Combine(build.Path, folder), reason);
    }

    [Fact(DisplayName = "T09a the host refuses the source folder of the web app, whose page refers to no built script")]
    public void SourceFolderRefusesTheStart()
    {
        using var build = new WebBuild();
        build.Write("index.html", "<!doctype html><script type=\"module\" src=\"/src/main.tsx\"></script>");

        AssertRefused(build.Path, "script in /assets");
    }

    [Theory(DisplayName = "T09a the host refuses to start when a served file is a symbolic link")]
    [InlineData("index.html")]
    [InlineData("favicon.svg")]
    [InlineData("assets/" + WebBuild.Script)]
    public void LinkedFileRefusesTheStart(string file)
    {
        using var build = new WebBuild();
        var path = Path.Combine(build.Path, file);
        File.Move(path, path + ".target");
        try
        {
            File.CreateSymbolicLink(path, path + ".target");
        }
        catch (IOException) when (OperatingSystem.IsWindows())
        {
            Assert.Skip("Windows gives file links only to administrators or in developer mode. Linux CI runs this case.");
        }

        AssertRefused(build.Path, Path.GetFileName(file));
    }

    [Fact(DisplayName = "T09a the host refuses to start when the assets folder is a link, but accepts a linked build folder")]
    public void OnlyTheBuildFolderItselfMayBeALink()
    {
        using var build = new WebBuild();
        using var linked = new WebBuild();
        var root = linked.Path + "-link";
        LinkFolder(root, build.Path);
        try
        {
            Validate(root);
        }
        finally
        {
            Directory.Delete(root);
        }

        var assets = Path.Combine(linked.Path, "assets");
        Directory.Move(assets, assets + "-target");
        LinkFolder(assets, assets + "-target");
        try
        {
            AssertRefused(linked.Path, "assets");
        }
        finally
        {
            Directory.Delete(assets);
        }
    }

    [Fact(DisplayName = "T09a the files checked at start-up are the files served, whatever happens to the folder later")]
    public async Task ServesTheFilesReadAtStartUp()
    {
        using var build = new WebBuild();
        await using var host = new CrmHost(_db.App(), settings: build.Settings);
        using var client = host.NewClient();

        // The first request comes after the change: nothing may be read lazily.
        build.Write("index.html", "changed");
        build.Delete("assets/" + WebBuild.Script);
        using var page = await client.SendAsync(HttpMethod.Get, "/");
        using var script = await client.SendAsync(HttpMethod.Get, "/assets/" + WebBuild.Script);

        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.Contains(WebBuild.EntryMarker, await page.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.OK, script.StatusCode);
        Assert.Equal(WebBuild.ScriptContent, await script.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    [Fact(DisplayName = "T09a the host process exits with code 1 and names the setting when the web build is missing")]
    public async Task ProcessExitsWithCodeOne()
    {
        var hostDll = Path.Combine(AppContext.BaseDirectory, "Alias.Crm.Host.dll");
        Assert.True(File.Exists(hostDll), hostDll);
        var start = new ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") is { Length: > 0 } muxer ? muxer : "dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            WorkingDirectory = AppContext.BaseDirectory
        };
        start.ArgumentList.Add(hostDll);
        start.Environment["ConnectionStrings__AliasApp"] = _db.App();
        start.Environment["ASPNETCORE_URLS"] = "http://127.0.0.1:0";
        start.Environment["ASPNETCORE_ENVIRONMENT"] = "Production";
        start.Environment["Alias__WebApp__Path"] = Path.Combine(AppContext.BaseDirectory, "no-such-web-build");

        using var process = new Process { StartInfo = start };
        Assert.True(process.Start());
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(60));
        var output = process.StandardOutput.ReadToEndAsync(CancellationToken.None);
        var error = process.StandardError.ReadToEndAsync(CancellationToken.None);
        try
        {
            await process.WaitForExitAsync(timeout.Token);
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }

        await output;
        Assert.Equal(1, process.ExitCode);
        Assert.Contains(T09aContract.PathKey, await error, StringComparison.Ordinal);
        Assert.DoesNotContain(_db.Passwords.App, await output + await error, StringComparison.Ordinal);
    }

    private static void AssertRefused(string path, string reason)
    {
        var exception = Assert.Throws<OptionsValidationException>(() => Validate(path));

        Assert.Contains(T09aContract.PathKey, exception.Message, StringComparison.Ordinal);
        Assert.Contains(reason, exception.Message, StringComparison.Ordinal);
    }

    /// <summary>The check the host runs before it starts.</summary>
    private static void Validate(string path)
    {
        var builder = Microsoft.Extensions.Hosting.Host.CreateEmptyApplicationBuilder(null);
        builder.Configuration[T09aContract.PathKey] = path;
        builder.Services.AddAliasWebApp();
        using var host = builder.Build();
        host.Services.GetRequiredService<IStartupValidator>().Validate();
    }

    /// <summary>A folder link: a junction on Windows, which needs no special right, a symbolic link elsewhere.</summary>
    private static void LinkFolder(string link, string target)
    {
        if (!OperatingSystem.IsWindows())
        {
            Directory.CreateSymbolicLink(link, target);
            return;
        }

        var start = new ProcessStartInfo("cmd.exe") { UseShellExecute = false, RedirectStandardOutput = true };
        foreach (var argument in new[] { "/c", "mklink", "/J", link, target })
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start)!;
        process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        Assert.Equal(0, process.ExitCode);
    }
}
