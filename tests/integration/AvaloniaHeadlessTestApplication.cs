using Avalonia;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Skia;
using C9CommsClock.UI;

[assembly: AvaloniaTestApplication(typeof(C9CommsClock.Tests.Integration.HeadlessTestApplication))]

namespace C9CommsClock.Tests.Integration;

public static class HeadlessTestApplication
{
    public static AppBuilder BuildAvaloniaApp()
    {
        return AppBuilder.Configure<App>()
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
    }
}