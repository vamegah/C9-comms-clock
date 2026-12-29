using System.Text;
using C9CommsClock.Data;
using Xunit;

namespace C9CommsClock.Tests.Integration;

public sealed class AtomicFileWriterTests
{
    [Fact]
    public void WriteReplacesTargetAndRemovesTemporaryFile()
    {
        using var directory = new TemporaryDirectory();
        var target = Path.Combine(directory.Path, "state.json");
        File.WriteAllText(target, "previous");

        AtomicFileWriter.Write(target, stream => stream.Write(Encoding.UTF8.GetBytes("replacement")));

        Assert.Equal("replacement", File.ReadAllText(target));
        Assert.Empty(Directory.GetFiles(directory.Path, "*.tmp"));
    }

    [Fact]
    public void InterruptedWritePreservesPreviousTargetAndCleansTemporaryFile()
    {
        using var directory = new TemporaryDirectory();
        var target = Path.Combine(directory.Path, "state.json");
        File.WriteAllText(target, "previous-valid-content");

        var exception = Assert.Throws<AtomicWriteException>(() => AtomicFileWriter.Write(target, stream =>
        {
            stream.Write(Encoding.UTF8.GetBytes("truncated"));
            throw new IOException("Simulated interruption before flush and rename.");
        }));

        Assert.Equal("C9-STORAGE-001", AtomicWriteException.ErrorCode);
        Assert.IsType<IOException>(exception.InnerException);
        Assert.Equal("previous-valid-content", File.ReadAllText(target));
        Assert.Empty(Directory.GetFiles(directory.Path, "*.tmp"));
    }

    [Fact]
    public void DirectoryCreationFailureUsesApprovedStorageCode()
    {
        using var directory = new TemporaryDirectory();
        var blockingFile = Path.Combine(directory.Path, "not-a-directory");
        File.WriteAllText(blockingFile, "preserve-me");
        var target = Path.Combine(blockingFile, "state.json");

        var exception = Assert.Throws<AtomicWriteException>(() => AtomicFileWriter.Write(
            target,
            stream => stream.Write(Encoding.UTF8.GetBytes("new-data"))));

        Assert.Equal("C9-STORAGE-001", AtomicWriteException.ErrorCode);
        Assert.Contains("preserve-me", File.ReadAllText(blockingFile));
        Assert.IsType<IOException>(exception.InnerException);
    }

    [Fact]
    public void RenameRetriesOnlyExactSharingViolation()
    {
        using var directory = new TemporaryDirectory();
        var target = Path.Combine(directory.Path, "state.json");
        File.WriteAllText(target, "previous");
        var attempts = 0;

        AtomicFileWriter.Write(
            target,
            stream => stream.Write(Encoding.UTF8.GetBytes("replacement")),
            (temporaryPath, targetPath) =>
            {
                attempts++;
                if (attempts <= 2)
                {
                    throw new SimulatedIOException(unchecked((int)0x80070020));
                }

                File.Move(temporaryPath, targetPath, overwrite: true);
            },
            File.Delete);

        Assert.Equal(3, attempts);
        Assert.Equal("replacement", File.ReadAllText(target));
    }

    [Fact]
    public void RenameDoesNotRetryOtherIoErrors()
    {
        using var directory = new TemporaryDirectory();
        var target = Path.Combine(directory.Path, "state.json");
        File.WriteAllText(target, "previous");
        var attempts = 0;

        var exception = Assert.Throws<AtomicWriteException>(() => AtomicFileWriter.Write(
            target,
            stream => stream.Write(Encoding.UTF8.GetBytes("replacement")),
            (_, _) =>
            {
                attempts++;
                throw new SimulatedIOException(unchecked((int)0x80070005));
            },
            File.Delete));

        Assert.Equal(1, attempts);
        Assert.Equal(unchecked((int)0x80070005), exception.HResult);
        Assert.Equal("previous", File.ReadAllText(target));
    }

    [Fact]
    public void SessionRecoveryWriterLeavesSharingViolationRetriesToItsOuterPolicy()
    {
        using var directory = new TemporaryDirectory();
        var target = Path.Combine(directory.Path, "state.json");
        File.WriteAllText(target, "previous");
        var attempts = 0;

        var exception = Assert.Throws<AtomicWriteException>(() => AtomicFileWriter.WriteWithoutSharingViolationRetries(
            target,
            stream => stream.Write(Encoding.UTF8.GetBytes("replacement")),
            (temporaryPath, targetPath) =>
            {
                attempts++;
                throw new SimulatedIOException(unchecked((int)0x80070020));
            },
            File.Delete));

        Assert.Equal(1, attempts);
        Assert.Equal(unchecked((int)0x80070020), exception.HResult);
        Assert.Equal("previous", File.ReadAllText(target));
        Assert.Empty(Directory.GetFiles(directory.Path, "*.tmp"));
    }

    [Fact]
    public void TempCleanupRetriesOnlyExactSharingViolation()
    {
        using var directory = new TemporaryDirectory();
        var target = Path.Combine(directory.Path, "state.json");
        File.WriteAllText(target, "previous");
        var cleanupAttempts = 0;

        var exception = Assert.Throws<AtomicWriteException>(() => AtomicFileWriter.Write(
            target,
            stream => stream.Write(Encoding.UTF8.GetBytes("replacement")),
            (_, _) => throw new SimulatedIOException(unchecked((int)0x80070005)),
            temporaryPath =>
            {
                cleanupAttempts++;
                if (cleanupAttempts <= 2)
                {
                    throw new SimulatedIOException(unchecked((int)0x80070020));
                }

                File.Delete(temporaryPath);
            }));

        Assert.Equal(3, cleanupAttempts);
        Assert.Equal(unchecked((int)0x80070005), exception.HResult);
        Assert.Equal("previous", File.ReadAllText(target));
        Assert.Empty(Directory.GetFiles(directory.Path, "*.tmp"));
    }

    [Fact]
    public void SharingViolationRetryExhaustionUsesStorageCodeAndPreservesTarget()
    {
        using var directory = new TemporaryDirectory();
        var target = Path.Combine(directory.Path, "state.json");
        File.WriteAllText(target, "previous");
        var attempts = 0;

        var exception = Assert.Throws<AtomicWriteException>(() => AtomicFileWriter.Write(
            target,
            stream => stream.Write(Encoding.UTF8.GetBytes("replacement")),
            (_, _) =>
            {
                attempts++;
                throw new SimulatedIOException(unchecked((int)0x80070020));
            },
            File.Delete));

        Assert.Equal(6, attempts);
        Assert.Equal("C9-STORAGE-001", AtomicWriteException.ErrorCode);
        Assert.Equal(unchecked((int)0x80070020), exception.HResult);
        Assert.Equal("previous", File.ReadAllText(target));
        Assert.Empty(Directory.GetFiles(directory.Path, "*.tmp"));
    }

    private sealed class SimulatedIOException : IOException
    {
        public SimulatedIOException(int hresult)
            : base("Simulated file-system sharing result.")
        {
            HResult = hresult;
        }
    }
}