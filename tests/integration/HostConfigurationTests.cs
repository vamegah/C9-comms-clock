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

        AppProcess.AssertExitCode(result, 0, nameof(HealthWritesValidStatusFileAndExitsSuccessfully));
        using var status = ReadStatus(Path.Combine(app.OutputDirectory, "data", "health.json"));
        Assert.Equal("ready", status.RootElement.GetProperty("status").GetString());
        Assert.Matches("^[0-9a-f]{40}$", status.RootElement.GetProperty("code_version").GetString() ?? string.Empty);
        AssertUtcTimestamp(status.RootElement.GetProperty("generated_at").GetString());
        Assert.Equal(
            ["config", "design_params", "dataset_manifest", "dataset_checksum", "dataset_schema", "baselines", "sqlite_migrations", "outcome_engine"],
            status.RootElement.GetProperty("checks").EnumerateArray()
                .Select(check => check.GetProperty("id").GetString() ?? string.Empty).ToArray());
        var checkResults = status.RootElement.GetProperty("checks").EnumerateArray()
            .ToDictionary(check => check.GetProperty("id").GetString()!, check => check.GetProperty("result").GetString()!);
        Assert.Equal("pass", checkResults["design_params"]);
        Assert.Equal("pass", checkResults["outcome_engine"]);
        Assert.All(checkResults.Values, result => Assert.NotEqual("not_configured", result));
        Assert.DoesNotContain(checkResults.Values, result => result == "fail");
        Assert.True(status.RootElement.GetProperty("config").GetProperty("loaded").GetBoolean());
        Assert.Equal("appsettings.json", status.RootElement.GetProperty("config").GetProperty("source").GetString());
        Assert.Equal("file", status.RootElement.GetProperty("config").GetProperty("layer").GetString());
        Assert.Equal("c9-synthetic-2026", status.RootElement.GetProperty("dataset").GetProperty("dataset_id").GetString());
        Assert.True(status.RootElement.GetProperty("dataset").GetProperty("synthetic").GetBoolean());
        AssertLogLines(result.StandardOutput);
        var logFiles = Directory.EnumerateFiles(Path.Combine(app.OutputDirectory, "data", "logs"), "commsclock-*.log").ToArray();
        Assert.Single(logFiles);
        AssertLogLines(File.ReadAllText(logFiles[0]));
    }

    [Fact]
    public async Task InvalidConfigurationExitsWithStableCodeAndWritesErrorStatus()
    {
        using var app = AppProcess.Create();
        WriteConfig(app, "{\"DataDir\":\"\"}");

        var result = await app.RunAsync(["--health"]);

        AppProcess.AssertExitCode(result, 4, nameof(InvalidConfigurationExitsWithStableCodeAndWritesErrorStatus));
        Assert.Contains("C9-CONFIG-006", result.StandardError);
        Assert.Contains("DataDir", result.StandardError);
        Assert.DoesNotContain(" at ", result.StandardError);
        using var status = ReadStatus(Path.Combine(app.OutputDirectory, "data", "health.json"));
        Assert.Equal("unready", status.RootElement.GetProperty("status").GetString());
        Assert.False(status.RootElement.TryGetProperty("code", out _));
        Assert.Contains("DataDir", status.RootElement.GetProperty("reasons")[0].GetString());
    }

    [Fact]
    public async Task InvalidConfigurationWithoutHealthExitsWithCodeAndFieldMessage()
    {
        using var app = AppProcess.Create();
        WriteConfig(app, "{\"DataDir\":\"\"}");

        var result = await app.RunAsync();

        AppProcess.AssertExitCode(result, 4, nameof(InvalidConfigurationWithoutHealthExitsWithCodeAndFieldMessage));
        Assert.Contains("C9-CONFIG-006", result.StandardError);
        Assert.Contains("DataDir", result.StandardError);
        Assert.DoesNotContain(" at ", result.StandardError);
    }

    [Fact]
    public async Task MalformedJsonExitsAsConfigurationErrorWithoutStackTrace()
    {
        using var app = AppProcess.Create();
        WriteConfig(app, "{");

        var result = await app.RunAsync(["--health"]);

        AppProcess.AssertExitCode(result, 4, nameof(MalformedJsonExitsAsConfigurationErrorWithoutStackTrace));
        Assert.Contains("C9-CONFIG-001", result.StandardError);
        Assert.DoesNotContain(" at ", result.StandardError);
    }

    [Fact]
    public async Task ConfigurationFileOverridesDefault()
    {
        using var app = AppProcess.Create();
        WriteConfig(app, "{\"DataDir\":\"file-data\"}");
        CopyDataDirectory(app, "file-data");
        var file = await app.RunAsync(["--health"]);
        AppProcess.AssertExitCode(file, 0, nameof(ConfigurationFileOverridesDefault));
        Assert.True(File.Exists(Path.Combine(app.OutputDirectory, "file-data", "health.json")));
    }

    [Fact]
    public async Task ConfigurationEnvironmentOverridesFileAndUnprefixedValueIsIgnored()
    {
        using var app = AppProcess.Create();
        WriteConfig(app, "{\"DataDir\":\"file-data\"}");
        var environment = new Dictionary<string, string>
        {
            ["C9_DATA_DIR"] = "environment-data",
            ["DATA_DIR"] = "unprefixed-data"
        };
        CopyDataDirectory(app, "environment-data");

        var environmentResult = await app.RunAsync(["--health"], environment);

        AppProcess.AssertExitCode(environmentResult, 0, nameof(ConfigurationEnvironmentOverridesFileAndUnprefixedValueIsIgnored));
        Assert.True(File.Exists(Path.Combine(app.OutputDirectory, "environment-data", "health.json")));
        Assert.False(Directory.Exists(Path.Combine(app.OutputDirectory, "unprefixed-data")));
    }

    [Fact]
    public async Task ConfigurationCommandLineOverridesEnvironment()
    {
        using var app = AppProcess.Create();
        WriteConfig(app, "{\"DataDir\":\"file-data\"}");
        CopyDataDirectory(app, "command-line-data");
        var environment = new Dictionary<string, string> { ["C9_DATA_DIR"] = "environment-data" };
        var commandLine = await app.RunAsync(["--health", "--data-dir", "command-line-data"], environment);

        AppProcess.AssertExitCode(commandLine, 0, nameof(ConfigurationCommandLineOverridesEnvironment));
        Assert.True(File.Exists(Path.Combine(app.OutputDirectory, "command-line-data", "health.json")));
    }

    [Fact]
    public async Task ConfigPathEnvironmentVariableSelectsTheBootstrapFile()
    {
        using var app = AppProcess.Create();
        var alternatePath = Path.Combine(app.OutputDirectory, "alternate.json");
        File.WriteAllText(alternatePath, "{\"DataDir\":\"alternate-data\"}");
        CopyDataDirectory(app, "alternate-data");

        var result = await app.RunAsync(
            ["--health"],
            new Dictionary<string, string> { ["C9_CONFIG_PATH"] = alternatePath });

        AppProcess.AssertExitCode(result, 0, nameof(ConfigPathEnvironmentVariableSelectsTheBootstrapFile));
        Assert.True(File.Exists(Path.Combine(app.OutputDirectory, "alternate-data", "health.json")));
    }

    [Fact]
    public async Task StrayYamlIsWarnedAboutAndNeverApplied()
    {
        using var app = AppProcess.Create();
        var configDirectory = Path.Combine(app.OutputDirectory, "config");
        Directory.CreateDirectory(configDirectory);
        File.WriteAllText(Path.Combine(configDirectory, "app.yaml"), "DataDirectory: yaml-data");

        var result = await app.RunAsync(["--health"]);

        AppProcess.AssertExitCode(result, 0, nameof(StrayYamlIsWarnedAboutAndNeverApplied));
        Assert.Contains("\"event\":\"CONFIG_IGNORED\"", result.StandardOutput, StringComparison.Ordinal);
        Assert.Contains("\"level\":\"Warning\"", result.StandardOutput, StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(app.OutputDirectory, "data", "health.json")));
        Assert.False(Directory.Exists(Path.Combine(app.OutputDirectory, "yaml-data")));
    }

    [Fact]
    public async Task MissingLegacyYamlDoesNotWarn()
    {
        using var app = AppProcess.Create();

        var result = await app.RunAsync(["--health"]);

        AppProcess.AssertExitCode(result, 0, nameof(MissingLegacyYamlDoesNotWarn));
        Assert.DoesNotContain("app.yaml", result.StandardOutput, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ValidateOnStartRejectsInvalidConfigurationWithoutResolvingOptions()
    {
        using var app = AppProcess.Create();
        WriteConfig(app, "{\"DataDir\":\" \"}");
        var originalDataDirectory = Environment.GetEnvironmentVariable("C9_DATA_DIR");
        Environment.SetEnvironmentVariable("C9_DATA_DIR", null);

        try
        {
            using var host = Program.CreateHostBuilder([], app.OutputDirectory).Build();
            var exception = await Assert.ThrowsAsync<OptionsValidationException>(() => host.StartAsync());
            Assert.Contains("DataDir", string.Join("; ", exception.Failures));
        }
        finally
        {
            Environment.SetEnvironmentVariable("C9_DATA_DIR", originalDataDirectory);
        }
    }

    [Fact]
    public async Task ValidateOnStartAllowsValidConfiguration()
    {
        using var app = AppProcess.Create();
        WriteConfig(app, "{\"DataDir\":\"valid-data\"}");
        var originalDataDirectory = Environment.GetEnvironmentVariable("C9_DATA_DIR");
        Environment.SetEnvironmentVariable("C9_DATA_DIR", null);

        try
        {
            using var host = Program.CreateHostBuilder([], app.OutputDirectory).Build();
            await host.StartAsync();
            await host.StopAsync();
        }
        finally
        {
            Environment.SetEnvironmentVariable("C9_DATA_DIR", originalDataDirectory);
        }
    }

    private static JsonDocument ReadStatus(string path)
    {
        return JsonDocument.Parse(File.ReadAllText(path));
    }

    private static void WriteConfig(AppProcess app, string json)
    {
        var configPath = Path.Combine(app.OutputDirectory, "src", "appsettings.json");
        Directory.CreateDirectory(Path.GetDirectoryName(configPath)!);
        File.WriteAllText(configPath, json);
    }

    private static void CopyDataDirectory(AppProcess app, string destinationName)
    {
        var sourceDirectory = Path.Combine(app.OutputDirectory, "data");
        var destinationDirectory = Path.Combine(app.OutputDirectory, destinationName);
        foreach (var file in Directory.EnumerateFiles(sourceDirectory, "*", SearchOption.AllDirectories))
        {
            var relativePath = Path.GetRelativePath(sourceDirectory, file);
            var destinationPath = Path.Combine(destinationDirectory, relativePath);
            Directory.CreateDirectory(Path.GetDirectoryName(destinationPath)!);
            File.Copy(file, destinationPath);
        }
    }

    private static void AssertLogLines(string content)
    {
        var requiredFields = new[] { "ts", "level", "event", "session_id", "state", "code_version" };
        var lines = content.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
        Assert.NotEmpty(lines);
        foreach (var line in lines)
        {
            using var logEvent = JsonDocument.Parse(line);
            var actualFields = logEvent.RootElement.EnumerateObject().Select(property => property.Name).ToHashSet(StringComparer.Ordinal);
            Assert.All(requiredFields, field => Assert.Contains(field, actualFields));
            Assert.Matches("^[0-9a-f]{40}$", logEvent.RootElement.GetProperty("code_version").GetString() ?? string.Empty);
        }
    }

    private static void AssertUtcTimestamp(string? value)
    {
        Assert.True(DateTimeOffset.TryParse(value, out var timestamp));
        Assert.Equal(TimeSpan.Zero, timestamp.Offset);
    }
}