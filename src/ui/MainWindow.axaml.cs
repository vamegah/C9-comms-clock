using Avalonia.Controls;
using Avalonia.Input;

namespace C9CommsClock.UI;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
    }

    private void OnKeyDown(object? sender, KeyEventArgs args)
    {
        if (DataContext is not PlayerViewModel viewModel)
        {
            return;
        }

        var result = viewModel.HandleKey(args.Key, args.KeyModifiers);
        if (result != PlayerInputResult.Unhandled)
        {
            args.Handled = true;
        }

        if (result == PlayerInputResult.Exit)
        {
            Close();
        }
    }

    private void OnPointerPressed(object? sender, PointerPressedEventArgs args)
    {
        RegisterActivity();
    }

    private void OnPointerReleased(object? sender, PointerReleasedEventArgs args)
    {
        RegisterActivity();
    }

    private void OnPointerMoved(object? sender, PointerEventArgs args)
    {
        RegisterActivity();
    }

    private void OnPointerWheelChanged(object? sender, PointerWheelEventArgs args)
    {
        RegisterActivity();
    }

    private void RegisterActivity()
    {
        if (DataContext is PlayerViewModel viewModel)
        {
            viewModel.RegisterActivity();
        }
    }

    private void OnClosing(object? sender, WindowClosingEventArgs args)
    {
        if (DataContext is PlayerViewModel viewModel)
        {
            args.Cancel = viewModel.ShouldCancelWindowClose;
        }
    }
}