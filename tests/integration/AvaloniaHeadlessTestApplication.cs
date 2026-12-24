using Avalonia;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;

[assembly: AvaloniaTestApplication(typeof(C9CommsClock.Tests.Integration.HeadlessTestApplication))]

namespace C9CommsClock.Tests.Integration;

public static class HeadlessTestApplication
{
    public static AppBuilder BuildAvaloniaApp()
    {
        return AppBuilder.Configure<HeadlessApplication>()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions());
    }
}

public sealed class HeadlessApplication : Application
{
    public override void Initialize()
    {
    }
}