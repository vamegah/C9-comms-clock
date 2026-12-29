using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Threading;

namespace C9CommsClock.Tests.Integration;

internal static class AccessibilityScreenshotCapture
{
    public static void Save(Control control, string fileName)
    {
        Dispatcher.UIThread.RunJobs();
        var repositoryRoot = FindRepositoryRoot();
        var screenshotDirectory = Path.Combine(repositoryRoot, "docs", "a11y", "screenshots");
        Directory.CreateDirectory(screenshotDirectory);
        var path = Path.Combine(screenshotDirectory, fileName);
        var size = new PixelSize(
            (int)Math.Ceiling(control.Bounds.Width),
            (int)Math.Ceiling(control.Bounds.Height));

        using var bitmap = new RenderTargetBitmap(size, new Vector(96, 96));
        bitmap.Render(control);
        Dispatcher.UIThread.RunJobs();
        bitmap.Save(path);
    }

    private static string FindRepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "C9-CommsClock.csproj")))
            {
                return directory.FullName;
            }
        }

        throw new DirectoryNotFoundException("Could not locate the repository root.");
    }
}