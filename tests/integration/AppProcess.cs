using System.Diagnostics;
using C9CommsClock;

namespace C9CommsClock.Tests.Integration;

internal sealed class AppProcess : IDisposable
{
    private readonly string _outputDirectory;

    private AppProcess(string outputDirectory)
    {
        _outputDirectory = outputDirectory;
        ApplicationPath = Path.Combine(outputDirectory, Path.GetFileName(typeof(Program).Assembly.Location));
    }

    public string OutputDirectory => _outputDirectory;

    private string ApplicationPath { get; }

    public static void AssertExitCode(ProcessResult result, int expected, string scenario)
    {
        Xunit.Assert.True(
            result.ExitCode == expected,
            $"{scenario}: expected exit {expected}, received {result.ExitCode}. stdout: {result.StandardOutput} stderr: {result.StandardError}");
    }

    public static AppProcess Create()
    {
        var sourceDirectory = Path.GetDirectoryName(typeof(Program).Assembly.Location)
            ?? throw new InvalidOperationException("The application assembly has no output directory.");
        var outputDirectory = Path.Combine(Path.GetTempPath(), $"C9-CommsClock-{Guid.NewGuid():N}");
        Directory.CreateDirectory(outputDirectory);

        foreach (var file in Directory.EnumerateFiles(sourceDirectory, "*", SearchOption.AllDirectories))
        {
            var relativePath = Path.GetRelativePath(sourceDirectory, file);
            var destinationPath = Path.Combine(outputDirectory, relativePath);
            Directory.CreateDirectory(Path.GetDirectoryName(destinationPath)!);
            File.Copy(file, destinationPath);
        }

        ClearRuntimeData(outputDirectory);
        return new AppProcess(outputDirectory);
    }

    private static void ClearRuntimeData(string outputDirectory)
    {
        var dataDirectory = Path.Combine(outputDirectory, "data");
        if (!Directory.Exists(dataDirectory))
        {
            return;
        }

        foreach (var fileName in new[] { "health.json", "status.json", "session.lock", "session.json" })
        {
            var filePath = Path.Combine(dataDirectory, fileName);
            if (File.Exists(filePath))
            {
                File.Delete(filePath);
            }
        }

        foreach (var databaseFile in Directory.EnumerateFiles(dataDirectory, "commsclock.db*", SearchOption.TopDirectoryOnly))
        {
            File.Delete(databaseFile);
        }

        foreach (var recoveredFile in Directory.EnumerateFiles(dataDirectory, "session.recovered.*.json", SearchOption.TopDirectoryOnly))
        {
            File.Delete(recoveredFile);
        }

        var logDirectory = Path.Combine(dataDirectory, "logs");
        if (Directory.Exists(logDirectory))
        {
            Directory.Delete(logDirectory, recursive: true);
        }
    }

    public async Task<ProcessResult> RunAsync(
        IReadOnlyList<string>? arguments = null,
        IReadOnlyDictionary<string, string>? environment = null)
    {
        var startInfo = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = OutputDirectory,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        startInfo.ArgumentList.Add(ApplicationPath);
        if (arguments is not null)
        {
            foreach (var argument in arguments)
            {
                startInfo.ArgumentList.Add(argument);
            }
        }

        foreach (var key in startInfo.Environment.Keys.Where(key => key.StartsWith("C9_", StringComparison.OrdinalIgnoreCase)).ToArray())
        {
            startInfo.Environment.Remove(key);
        }

        if (environment is not null)
        {
            foreach (var pair in environment)
            {
                startInfo.Environment[pair.Key] = pair.Value;
            }
        }

        using var process = Process.Start(startInfo)
            ?? throw new InvalidOperationException("The application process could not be started.");
        var standardOutput = process.StandardOutput.ReadToEndAsync();
        var standardError = process.StandardError.ReadToEndAsync();

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        try
        {
            await process.WaitForExitAsync(timeout.Token);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            throw new TimeoutException("The application did not exit within 30 seconds.");
        }

        return new ProcessResult(process.ExitCode, await standardOutput, await standardError);
    }

    public void Dispose()
    {
        if (!Directory.Exists(_outputDirectory))
        {
            return;
        }

        for (var attempt = 0; ; attempt++)
        {
            try
            {
                foreach (var file in Directory.EnumerateFiles(_outputDirectory, "*", SearchOption.AllDirectories))
                {
                    File.SetAttributes(file, FileAttributes.Normal);
                }

                foreach (var directory in Directory.EnumerateDirectories(_outputDirectory, "*", SearchOption.AllDirectories)
                             .OrderByDescending(path => path.Length))
                {
                    File.SetAttributes(directory, FileAttributes.Normal);
                }

                Directory.Delete(OutputDirectory, recursive: true);
                return;
            }
            catch (Exception exception) when (
                attempt < 5
                && exception is (IOException or UnauthorizedAccessException))
            {
                Thread.Sleep(TimeSpan.FromMilliseconds(Math.Min(250 * (1 << attempt), 2000)));
            }
        }
    }
}

internal sealed record ProcessResult(int ExitCode, string StandardOutput, string StandardError);