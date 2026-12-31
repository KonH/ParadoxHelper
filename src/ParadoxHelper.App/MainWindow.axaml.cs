using Avalonia.Controls;
using ParadoxHelper.App.ViewModels;

namespace ParadoxHelper.App;

public partial class MainWindow : Window
{
    public MainWindow() : this(ShellViewModel.CreateDefault()) { }

    public MainWindow(ShellViewModel shell)
    {
        InitializeComponent();
        DataContext = shell;
        void UpdateChatVisibility() => shell.SetWindowVisible(IsVisible && WindowState != WindowState.Minimized);
        PropertyChanged += (_, args) =>
        {
            if (args.Property == IsVisibleProperty || args.Property == WindowStateProperty) UpdateChatVisibility();
        };
        UpdateChatVisibility();
        Opened += async (_, _) => await shell.Diagnostics.RefreshCommand.ExecuteAsync(null);
        Closing += async (_, args) =>
        {
            if (disposed) return;
            args.Cancel = true;
            if (closing) return;
            closing = true;
            try { await shell.DisposeAsync(); }
            catch (Exception exception) { shell.Chat.Lines.Add(new(ChatRole.Error, $"Shutdown failed: {exception.Message}")); }
            disposed = true;
            Close();
        };
    }

    private bool disposed;
    private bool closing;
}
