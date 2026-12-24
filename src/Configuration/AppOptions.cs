using Microsoft.Extensions.Options;

namespace C9CommsClock.Configuration;

public sealed class AppOptions
{
    public string ConfigPath { get; set; } = "src/appsettings.json";

    public string DataDir { get; set; } = "data";

    public string LogLevel { get; set; } = "Information";

    public bool Kiosk { get; set; }

    public string IpcEndpoint { get; set; } = "commsclock.sock";

    public int SessionIdleSec { get; set; } = 120;
}

public sealed class AppOptionsValidator : IValidateOptions<AppOptions>
{
    public ValidateOptionsResult Validate(string? name, AppOptions options)
    {
        var failures = new List<string>();
        if (string.IsNullOrWhiteSpace(options.ConfigPath))
        {
            failures.Add("ConfigPath: must be a non-empty path.");
        }

        if (string.IsNullOrWhiteSpace(options.DataDir))
        {
            failures.Add("DataDir: must be a non-empty path.");
        }

        if (!new[] { "Trace", "Debug", "Information", "Warning", "Error", "Critical" }
                .Contains(options.LogLevel, StringComparer.OrdinalIgnoreCase))
        {
            failures.Add("LogLevel: must be Trace, Debug, Information, Warning, Error, or Critical.");
        }

        if (string.IsNullOrWhiteSpace(options.IpcEndpoint))
        {
            failures.Add("IpcEndpoint: must be a non-empty value.");
        }

        if (options.SessionIdleSec <= 0)
        {
            failures.Add("SessionIdleSec: must be greater than zero.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}