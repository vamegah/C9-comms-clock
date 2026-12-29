using System.Diagnostics;
using Xunit;

namespace C9CommsClock.Tests.Integration;

public sealed class BoothInstallerTests
{
    [Fact]
    public void InstallerCopiesPackageCreatesDataDirectoryAndCurrentUserShortcut()
    {
        using var directory = new TemporaryDirectory();
        var publishDirectory = Path.Combine(directory.Path, "publish");
        var installDirectory = Path.Combine(directory.Path, "LocalAppData", "Programs", "C9CommsClock");
        var shortcutDirectory = Path.Combine(directory.Path, "StartMenu");
        Directory.CreateDirectory(Path.Combine(publishDirectory, "src"));
        Directory.CreateDirectory(Path.Combine(publishDirectory, "locales"));
        Directory.CreateDirectory(Path.Combine(publishDirectory, "data", "fixtures"));
        File.WriteAllText(Path.Combine(publishDirectory, "C9-CommsClock.exe"), "published-executable");
        File.WriteAllText(Path.Combine(publishDirectory, "src", "appsettings.json"), "{\"DataDir\":\"data\"}");
        File.WriteAllText(Path.Combine(publishDirectory, "locales", "en.json"), "{}");
        File.WriteAllText(Path.Combine(publishDirectory, "data", "fixtures", "manifest.json"), "{}");
        var scriptPath = Path.Combine(FindRepositoryRoot(), "scripts", "install-booth.ps1");

        using var process = new Process
        {
            StartInfo = CreateInstallerStartInfo(scriptPath, publishDirectory, installDirectory, shortcutDirectory)
        };

        Assert.True(process.Start());
        var stdout = process.StandardOutput.ReadToEnd();
        var stderr = process.StandardError.ReadToEnd();
        Assert.True(process.WaitForExit(30000), "Installer process did not finish in time.");

        Assert.True(process.ExitCode == 0, $"Installer failed. stdout: {stdout} stderr: {stderr}");
        Assert.Equal("published-executable", File.ReadAllText(Path.Combine(installDirectory, "C9-CommsClock.exe")));
        Assert.True(Directory.Exists(Path.Combine(installDirectory, "data")));
        Assert.True(File.Exists(Path.Combine(installDirectory, "src", "appsettings.json")));
        Assert.True(File.Exists(Path.Combine(shortcutDirectory, "C9 CommsClock.lnk")));
    }

    [Fact]
    public void InstallerRejectsOverlappingPublishAndInstallDirectories()
    {
        using var directory = new TemporaryDirectory();
        var publishDirectory = Path.Combine(directory.Path, "publish");
        var installDirectory = Path.Combine(publishDirectory, "nested-install");
        var shortcutDirectory = Path.Combine(directory.Path, "StartMenu");
        Directory.CreateDirectory(publishDirectory);
        var scriptPath = Path.Combine(FindRepositoryRoot(), "scripts", "install-booth.ps1");

        using var process = new Process
        {
            StartInfo = CreateInstallerStartInfo(scriptPath, publishDirectory, installDirectory, shortcutDirectory)
        };
        Assert.True(process.Start());
        var stdout = process.StandardOutput.ReadToEnd();
        var stderr = process.StandardError.ReadToEnd();
        Assert.True(process.WaitForExit(30000), "Installer process did not finish in time.");

        Assert.NotEqual(0, process.ExitCode);
        Assert.Contains("must not overlap", stdout + stderr, StringComparison.OrdinalIgnoreCase);
        Assert.False(Directory.Exists(installDirectory));
    }

    private static ProcessStartInfo CreateInstallerStartInfo(
        string scriptPath,
        string publishDirectory,
        string installDirectory,
        string shortcutDirectory)
    {
        var startInfo = new ProcessStartInfo("powershell.exe")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false
        };
        foreach (var argument in new[]
                 {
                     "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", scriptPath,
                     "-PublishDirectory", publishDirectory, "-InstallDirectory", installDirectory,
                     "-ShortcutDirectory", shortcutDirectory
                 })
        {
            startInfo.ArgumentList.Add(argument);
        }

        return startInfo;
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