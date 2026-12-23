using System.Text.Json;
using C9CommsClock;
using Microsoft.Extensions.Options;
using Xunit;

[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace C9CommsClock.Tests.Integration;

public sealed class HostConfigurationTests
{
    [Fact]
    public async Task HealthWritesValidStatusFileAndExitsSuccessfully()
    {
        using var app = AppProcess.Create();

        var result = await app.RunAsync(["--health"]);

        Assert.Equal(0, result.ExitCode);
        using var status = ReadStatus(Path.Combine(app.OutputDirectory, "data", "status.json"));
        Assert.Equal("ok", status.RootElement.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, status.RootElement.GetProperty("code").ValueKind);
        Assert.Empty(status.RootElement.GetProperty("errors").EnumerateArray());
        AssertUtcTimestamp(status.RootElement.GetProperty("generated_at").GetString());
    }

    [Fact]
    public async Task InvalidConfigurationExitsWithStableCodeAndWritesErrorStatus()
    {
        using var app = AppProcess.Create();
        File.WriteAllText(Path.Combine(app.OutputDirectory, "appsettings.json"), "{\"DataDirectory\":\"\"}");

        var result = await app.RunAsync(["--health"]);

        Assert.Equal(1, result.ExitCode);
        Assert.Contains("C9-CONFIG-006", result.StandardError);
        Assert.Contains("DataDirectory", result.StandardError);
        Assert.DoesNotContain(" at C9CommsClock.", result.StandardError);
        using var status = ReadStatus(Path.Combine(app.OutputDirectory, "data", "status.json"));
        Assert.Equal("error", status.RootElement.GetProperty("status").GetString());
        Assert.Equal("C9-CONFIG-006", status.RootElement.GetProperty("code").GetString());
        Assert.Contains(
            status.RootElement.GetProperty("errors").EnumerateArray().Select(error => error.GetString()),
            error => error is not null && error.Contains("DataDirectory", StringComparison.Ordinal));
    }

    [Fact]
    public async Task InvalidConfigurationWithoutHealthExitsWithCodeAndFieldMessage()
    {
        using var app = AppProcess.Create();
        File.WriteAllText(Path.Combine(app.OutputDirectory, "appsettings.json"), "{\"DataDirectory\":\"\"}");

        var result = await app.RunAsync();

        Assert.Equal(1, result.ExitCode);
        Assert.Contains("C9-CONFIG-006", result.StandardError);
        Assert.Contains("DataDirectory", result.StandardError);
        Assert.DoesNotContain(" at C9CommsClock.", result.StandardError);
    }

    [Fact]
    public async Task MalformedJsonExitsAsConfigurationErrorWithoutStackTrace()
    {
        using var app = AppProcess.Create();
        File.WriteAllText(Path.Combine(app.OutputDirectory, "appsettings.json"), "{");

        var result = await app.RunAsync(["--health"]);

        Assert.Equal(1, result.ExitCode);
        Assert.Contains("C9-CONFIG-006", result.StandardError);
        Assert.DoesNotContain(" at C9CommsClock.", result.StandardError);
        using var status = ReadStatus(Path.Combine(app.OutputDirectory, "data", "status.json"));
        Assert.Equal("C9-CONFIG-006", status.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task ConfigurationPrecedenceIsDefaultThenFileThenPrefixedEnvironmentThenCommandLine()
    {
        using var app = AppProcess.Create();
        File.Delete(Path.Combine(app.OutputDirectory, "appsettings.json"));

        var defaults = await app.RunAsync(["--health"]);
        Assert.Equal(0, defaults.ExitCode);
        Assert.True(File.Exists(Path.Combine(app.OutputDirectory, "data", "status.json")));

        File.WriteAllText(Path.Combine(app.OutputDirectory, "appsettings.json"), "{\"DataDirectory\":\"file-data\"}");
        var file = await app.RunAsync(["--health"]);
        Assert.Equal(0, file.ExitCode);
        Assert.True(File.Exists(Path.Combine(app.OutputDirectory, "file-data", "status.json")));

        var environment = new Dictionary<string, string>
        {
            ["C9_DataDirectory"] = "environment-data"
        };
        var environmentResult = await app.RunAsync(["--health"], environment);
        Assert.Equal(0, environmentResult.ExitCode);
        Assert.True(File.Exists(Path.Combine(app.OutputDirectory, "environment-data", "status.json")));

        environment["DataDirectory"] = "unprefixed-data";
        var commandLine = await app.RunAsync(["--health", "--DataDirectory", "command-line-data"], environment);
        Assert.Equal(0, commandLine.ExitCode);
        Assert.True(File.Exists(Path.Combine(app.OutputDirectory, "command-line-data", "status.json")));
        Assert.False(Directory.Exists(Path.Combine(app.OutputDirectory, "unprefixed-data")));
    }

    [Fact]
    public async Task StrayYamlIsWarnedAboutAndNeverApplied()
    {
        using var app = AppProcess.Create();
        var configDirectory = Path.Combine(app.OutputDirectory, "config");
        Directory.CreateDirectory(configDirectory);
        File.WriteAllText(Path.Combine(configDirectory, "app.yaml"), "DataDirectory: yaml-data");

        var result = await app.RunAsync(["--health"]);

        Assert.Equal(0, result.ExitCode);
        Assert.Contains("WARN", result.StandardOutput, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("config", result.StandardOutput, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("app.yaml", result.StandardOutput, StringComparison.OrdinalIgnoreCase);
        Assert.True(File.Exists(Path.Combine(app.OutputDirectory, "data", "status.json")));
        Assert.False(Directory.Exists(Path.Combine(app.OutputDirectory, "yaml-data")));
    }

    [Fact]
    public async Task MissingLegacyYamlDoesNotWarn()
    {
        using var app = AppProcess.Create();

        var result = await app.RunAsync(["--health"]);

        Assert.Equal(0, result.ExitCode);
        Assert.DoesNotContain("app.yaml", result.StandardOutput, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ValidateOnStartRejectsInvalidConfigurationWithoutResolvingOptions()
    {
        using var app = AppProcess.Create();
        File.WriteAllText(Path.Combine(app.OutputDirectory, "appsettings.json"), "{\"DataDirectory\":\" \"}");
        var originalDataDirectory = Environment.GetEnvironmentVariable("C9_DataDirectory");
        Environment.SetEnvironmentVariable("C9_DataDirectory", null);

        try
        {
            using var host = Program.CreateHostBuilder([], app.OutputDirectory).Build();
            var exception = await Assert.ThrowsAsync<OptionsValidationException>(() => host.StartAsync());
            Assert.Contains("DataDirectory", string.Join("; ", exception.Failures));
        }
        finally
        {
            Environment.SetEnvironmentVariable("C9_DataDirectory", originalDataDirectory);
        }
    }

    [Fact]
    public async Task ValidateOnStartAllowsValidConfiguration()
    {
        using var app = AppProcess.Create();
        File.WriteAllText(Path.Combine(app.OutputDirectory, "appsettings.json"), "{\"DataDirectory\":\"valid-data\"}");
        var originalDataDirectory = Environment.GetEnvironmentVariable("C9_DataDirectory");
        Environment.SetEnvironmentVariable("C9_DataDirectory", null);

        try
        {
            using var host = Program.CreateHostBuilder([], app.OutputDirectory).Build();
            await host.StartAsync();
            await host.StopAsync();
        }
        finally
        {
            Environment.SetEnvironmentVariable("C9_DataDirectory", originalDataDirectory);
        }
    }

    private static JsonDocument ReadStatus(string path)
    {
        return JsonDocument.Parse(File.ReadAllText(path));
    }

    private static void AssertUtcTimestamp(string? value)
    {
        Assert.True(DateTimeOffset.TryParse(value, out var timestamp));
        Assert.Equal(TimeSpan.Zero, timestamp.Offset);
    }
}