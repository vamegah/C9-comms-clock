using System.Diagnostics;
using Xunit;

namespace C9CommsClock.Tests.Integration;

public sealed class PublishedOfflineTests
{
    [Fact]
    public async Task SelfContainedSingleFileRunsOfflineSmoke()
    {
        using var directory = new TemporaryDirectory();
        var repositoryRoot = FindRepositoryRoot();
        var publishDirectory = Path.Combine(directory.Path, "publish");
        Directory.CreateDirectory(publishDirectory);

        using var publish = new Process
        {
            StartInfo = CreateProcessStartInfo("dotnet", [
                "publish",
                Path.Combine(repositoryRoot, "C9-CommsClock.csproj"),
                "--configuration",
                "Release",
                "--no-restore",
                "--nologo",
                "-p:PublishProfile=Booth-win-x64",
                "--output",
                publishDirectory
            ])
        };
        Assert.True(publish.Start());
        var publishOutput = await publish.StandardOutput.ReadToEndAsync();
        var publishError = await publish.StandardError.ReadToEndAsync();
        await publish.WaitForExitAsync().WaitAsync(TimeSpan.FromMinutes(3));
        Assert.True(publish.ExitCode == 0, $"Publish failed. stdout: {publishOutput} stderr: {publishError}");

        var executable = Path.Combine(publishDirectory, "C9-CommsClock.exe");
        Assert.True(File.Exists(executable));
        Assert.False(File.Exists(Path.Combine(publishDirectory, "C9-CommsClock.dll")));
        Assert.True(File.Exists(Path.Combine(publishDirectory, "src", "appsettings.json")));
        Assert.True(File.Exists(Path.Combine(publishDirectory, "data", "fixtures", "manifest.json")));

        var networkBlockedCiRun = Environment.GetEnvironmentVariable("C9_TEST_BLOCK_NETWORK") == "1"
            && Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true";
        var smokeStartInfo = networkBlockedCiRun
            ? CreateProcessStartInfo("powershell.exe", [
                "-NoProfile",
                "-NonInteractive",
                "-ExecutionPolicy",
                "Bypass",
                "-File",
                Path.Combine(repositoryRoot, "scripts", "test-offline-booth.ps1"),
                "-ExecutablePath",
                executable,
                "-WorkingDirectory",
                publishDirectory
            ])
            : CreateProcessStartInfo(executable, ["--offline", "--smoke"], publishDirectory);
        using var smoke = new Process { StartInfo = smokeStartInfo };
        Assert.True(smoke.Start());
        var smokeOutput = await smoke.StandardOutput.ReadToEndAsync();
        var smokeError = await smoke.StandardError.ReadToEndAsync();
        await smoke.WaitForExitAsync().WaitAsync(TimeSpan.FromMinutes(2));
        Assert.True(smoke.ExitCode == 0, $"Published smoke failed. stdout: {smokeOutput} stderr: {smokeError}");

        var installDirectory = Path.Combine(directory.Path, "LocalAppData", "Programs", "C9CommsClock");
        var shortcutDirectory = Path.Combine(directory.Path, "StartMenu");
        using var install = new Process
        {
            StartInfo = CreateProcessStartInfo("powershell.exe", [
                "-NoProfile",
                "-NonInteractive",
                "-ExecutionPolicy",
                "Bypass",
                "-File",
                Path.Combine(repositoryRoot, "scripts", "install-booth.ps1"),
                "-PublishDirectory",
                publishDirectory,
                "-InstallDirectory",
                installDirectory,
                "-ShortcutDirectory",
                shortcutDirectory
            ])
        };
        Assert.True(install.Start());
        var installOutput = await install.StandardOutput.ReadToEndAsync();
        var installError = await install.StandardError.ReadToEndAsync();
        await install.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(30));
        Assert.True(install.ExitCode == 0, $"Installer failed. stdout: {installOutput} stderr: {installError}");
        Assert.True(File.Exists(Path.Combine(shortcutDirectory, "C9 CommsClock.lnk")));
        Assert.True(Directory.Exists(Path.Combine(installDirectory, "data")));

        using var installedSmoke = new Process
        {
            StartInfo = CreateProcessStartInfo(
                Path.Combine(installDirectory, "C9-CommsClock.exe"),
                ["--offline", "--smoke"],
                installDirectory)
        };
        Assert.True(installedSmoke.Start());
        var installedOutput = await installedSmoke.StandardOutput.ReadToEndAsync();
        var installedError = await installedSmoke.StandardError.ReadToEndAsync();
        await installedSmoke.WaitForExitAsync().WaitAsync(TimeSpan.FromMinutes(2));
        Assert.True(
            installedSmoke.ExitCode == 0,
            $"Installed smoke failed. stdout: {installedOutput} stderr: {installedError}");

        var installedExecutable = Path.Combine(installDirectory, "C9-CommsClock.exe");
        await AssertGuiModeStartsAsync(installedExecutable, [], installDirectory, "player");
        await AssertGuiModeStartsAsync(installedExecutable, ["--crowd"], installDirectory, "crowd");
    }

    [Fact]
    public void RuntimeSourceContainsNoExternalHttpClient()
    {
        var sourceRoot = Path.Combine(FindRepositoryRoot(), "src");
        var networkClientNames = new[] { "HttpClient", "WebClient", "HttpWebRequest", "SocketsHttpHandler" };

        foreach (var sourcePath in Directory.EnumerateFiles(sourceRoot, "*.cs", SearchOption.AllDirectories))
        {
            var source = File.ReadAllText(sourcePath);
            Assert.DoesNotContain(networkClientNames, name => source.Contains(name, StringComparison.Ordinal));
        }
    }

    private static ProcessStartInfo CreateProcessStartInfo(
        string executable,
        IEnumerable<string> arguments,
        string? workingDirectory = null)
    {
        var startInfo = new ProcessStartInfo(executable)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = workingDirectory ?? FindRepositoryRoot()
        };
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        return startInfo;
    }

    private static async Task AssertGuiModeStartsAsync(
        string executable,
        IEnumerable<string> arguments,
        string workingDirectory,
        string mode)
    {
        using var process = new Process
        {
            StartInfo = CreateProcessStartInfo(executable, arguments, workingDirectory)
        };
        Assert.True(process.Start());
        var stdoutTask = process.StandardOutput.ReadToEndAsync();
        var stderrTask = process.StandardError.ReadToEndAsync();
        var stayedRunning = false;

        try
        {
            await Task.Delay(TimeSpan.FromSeconds(2));
            stayedRunning = !process.HasExited;
        }
        finally
        {
            if (!process.HasExited)
            {
                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch (InvalidOperationException) when (process.HasExited)
                {
                }

                await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(30));
            }
        }

        var stdout = await stdoutTask;
        var stderr = await stderrTask;
        Assert.True(stayedRunning, $"Installed {mode} mode exited during startup. stdout: {stdout} stderr: {stderr}");
    }

    private static string FindRepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "C9-CommsClock.csproj")))
            {
                return directory.FullName;
            }
        }

        throw new DirectoryNotFoundException("Could not locate the repository root.");
    }
}