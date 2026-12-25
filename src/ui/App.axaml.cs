using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;

namespace C9CommsClock.UI;

public partial class App : Application
{
    private PlayerViewModel? _playerViewModel;
    private CrowdViewModel? _crowdViewModel;

    public App()
    {
    }

    public App(PlayerViewModel viewModel)
    {
        _playerViewModel = viewModel;
    }

    public App(CrowdViewModel viewModel)
    {
        _crowdViewModel = viewModel;
    }

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            if (_playerViewModel is not null)
            {
                desktop.MainWindow = new MainWindow { DataContext = _playerViewModel };
                _playerViewModel.RegisterActivity();
            }
            else if (_crowdViewModel is not null)
            {
                desktop.MainWindow = new CrowdWindow { DataContext = _crowdViewModel };
            }
            else
            {
                throw new InvalidOperationException("A desktop view model was not supplied.");
            }
        }

        base.OnFrameworkInitializationCompleted();
    }
}