using Microsoft.Extensions.Options;

namespace C9CommsClock.Configuration;

public sealed class AppOptions
{
    public string DataDirectory { get; set; } = "data";
}

public sealed class AppOptionsValidator : IValidateOptions<AppOptions>
{
    public ValidateOptionsResult Validate(string? name, AppOptions options)
    {
        return string.IsNullOrWhiteSpace(options.DataDirectory)
            ? ValidateOptionsResult.Fail("DataDirectory: must be a non-empty path.")
            : ValidateOptionsResult.Success;
    }
}