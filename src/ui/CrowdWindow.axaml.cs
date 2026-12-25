using Avalonia.Controls;
using Avalonia.Input;

namespace C9CommsClock.UI;

public partial class CrowdWindow : Window
{
    public CrowdWindow()
    {
        InitializeComponent();
    }

    private void OnKeyDown(object? sender, KeyEventArgs args)
    {
        if (DataContext is CrowdViewModel viewModel && viewModel.HandleKey(args.Key))
        {
            args.Handled = true;
        }
    }
}