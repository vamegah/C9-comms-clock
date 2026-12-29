namespace C9CommsClock.Tests.Integration;

internal sealed class TemporaryDirectory : IDisposable
{
    public TemporaryDirectory()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"c9-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public void Dispose()
    {
        if (Directory.Exists(Path))
        {
            for (var attempt = 0; ; attempt++)
            {
                try
                {
                    ClearReadOnlyAttributes(Path);
                    Directory.Delete(Path, recursive: true);
                    return;
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    if (attempt >= 30)
                    {
                        throw new IOException($"Could not clean test-owned temporary directory '{Path}'.", exception);
                    }

                    Thread.Sleep(TimeSpan.FromMilliseconds(100 * (1 << Math.Min(attempt, 4))));
                }
            }
        }
    }

    private static void ClearReadOnlyAttributes(string directoryPath)
    {
        foreach (var filePath in Directory.EnumerateFiles(directoryPath, "*", SearchOption.AllDirectories))
        {
            var attributes = File.GetAttributes(filePath);
            if ((attributes & FileAttributes.ReadOnly) != 0)
            {
                File.SetAttributes(filePath, attributes & ~FileAttributes.ReadOnly);
            }
        }

        foreach (var nestedDirectoryPath in Directory.EnumerateDirectories(directoryPath, "*", SearchOption.AllDirectories)
                     .Prepend(directoryPath))
        {
            var attributes = File.GetAttributes(nestedDirectoryPath);
            if ((attributes & FileAttributes.ReadOnly) != 0)
            {
                File.SetAttributes(nestedDirectoryPath, attributes & ~FileAttributes.ReadOnly);
            }
        }
    }
}