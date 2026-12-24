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

        return new AppProcess(outputDirectory);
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
    }
}

internal sealed record ProcessResult(int ExitCode, string StandardOutput, string StandardError);