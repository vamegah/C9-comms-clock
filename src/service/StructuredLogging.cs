using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using Serilog.Formatting;
using Serilog.Sinks.File;

namespace C9CommsClock.Service;

public static class StructuredLogging
{
    public static void Register(IServiceCollection services, string minimumLevel, string dataDirectory)
    {
        var parsedLevel = ParseLevelOrDefault(minimumLevel);
        var formatter = new FoundationJsonFormatter();
        var outputDirectory = Path.Combine(dataDirectory, "logs");
        Directory.CreateDirectory(outputDirectory);
        var outputPath = Path.Combine(outputDirectory, "commsclock-.log");

        services.AddSerilog((_, loggerConfiguration) => loggerConfiguration
            .MinimumLevel.Is(parsedLevel)
            .WriteTo.Sink(new StandardOutputSink(formatter))
            .WriteTo.File(formatter, outputPath, rollingInterval: RollingInterval.Day, shared: true));
    }

    public static LogEventLevel ParseLevelOrDefault(string? level)
    {
        if (string.Equals(level, "Trace", StringComparison.OrdinalIgnoreCase))
        {
            return LogEventLevel.Verbose;
        }

        if (string.Equals(level, "Critical", StringComparison.OrdinalIgnoreCase))
        {
            return LogEventLevel.Fatal;
        }

        return Enum.TryParse<LogEventLevel>(level, ignoreCase: true, out var parsed)
            ? parsed
            : LogEventLevel.Information;
    }
}

internal static class CodeVersion
{
    public static string Current
    {
        get
        {
            var informationalVersion = typeof(CodeVersion).Assembly
                .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
            var separator = informationalVersion?.LastIndexOf('+') ?? -1;
            var revision = separator >= 0 ? informationalVersion![(separator + 1)..] : null;
            return revision is { Length: 40 } && revision.All(Uri.IsHexDigit) ? revision : "unknown";
        }
    }
}

internal sealed class FoundationJsonFormatter : ITextFormatter
{
    public void Format(LogEvent logEvent, TextWriter output)
    {
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteString("ts", logEvent.Timestamp.UtcDateTime.ToString("O", CultureInfo.InvariantCulture));
            writer.WriteString("level", FormatLevel(logEvent.Level));
            writer.WriteString("event", GetProperty(logEvent, "event") ?? logEvent.MessageTemplate.Text);
            WriteNullableString(writer, "code", GetProperty(logEvent, "Code"));
            WriteNullableString(writer, "session_id", GetProperty(logEvent, "session_id"));
            WriteNullableString(writer, "state", GetProperty(logEvent, "state"));
            writer.WriteString("code_version", CodeVersion.Current);
            writer.WriteEndObject();
        }

        output.Write(Encoding.UTF8.GetString(buffer.ToArray()));
        output.WriteLine();
    }

    private static string FormatLevel(LogEventLevel level)
    {
        return level switch
        {
            LogEventLevel.Verbose => "Trace",
            LogEventLevel.Fatal => "Critical",
            _ => level.ToString()
        };
    }

    private static string? GetProperty(LogEvent logEvent, string name)
    {
        return logEvent.Properties.TryGetValue(name, out var property)
            ? property is ScalarValue scalar ? scalar.Value?.ToString() : property.ToString()
            : null;
    }

    private static void WriteNullableString(Utf8JsonWriter writer, string name, string? value)
    {
        if (value is null)
        {
            writer.WriteNull(name);
        }
        else
        {
            writer.WriteString(name, value);
        }
    }
}

internal sealed class StandardOutputSink : ILogEventSink
{
    private readonly ITextFormatter _formatter;
    private readonly object _sync = new();

    public StandardOutputSink(ITextFormatter formatter)
    {
        _formatter = formatter;
    }

    public void Emit(LogEvent logEvent)
    {
        lock (_sync)
        {
            _formatter.Format(logEvent, Console.Out);
        }
    }
}