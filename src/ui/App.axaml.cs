using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;

namespace C9CommsClock.UI;

public partial class App : Application
{
    private PlayerViewModel? _viewModel;

    public App()
    {
    }

    public App(PlayerViewModel viewModel)
    {
        _viewModel = viewModel;
    }

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = new MainWindow
            {
                DataContext = _viewModel ?? throw new InvalidOperationException("The player view model was not supplied.")
            };
            _viewModel.RegisterActivity();
        }

        base.OnFrameworkInitializationCompleted();
    }
}