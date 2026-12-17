
using System.Collections.Specialized;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using uchat.ViewModels;

namespace uchat.Views;

public partial class ChatWindowView : UserControl
{
    private ChatWindowViewModel? _viewModel;

    public ChatWindowView()
    {
        InitializeComponent();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        if (_viewModel is not null)
            _viewModel.Messages.CollectionChanged -= OnMessagesChanged;

        _viewModel = DataContext as ChatWindowViewModel;

        if (_viewModel is not null)
        {
            _viewModel.Messages.CollectionChanged += OnMessagesChanged;
            ScrollToEndLater();
        }

        base.OnDataContextChanged(e);
    }

    private void OnMessagesChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.Action == NotifyCollectionChangedAction.Add)
            ScrollToEndLater();
    }

    private void MessageBorder_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.ClickCount != 2)
            return;

        if (sender is not Border border ||
            border.DataContext is not ChatMessageItem message)
            return;

        if (message.ReactCommand.CanExecute("❤️"))
            message.ReactCommand.Execute("❤️");

        e.Handled = true;
    }

    private void ScrollToEndLater() =>
        Dispatcher.UIThread.Post(
            () => MessagesScroll.ScrollToEnd(),
            DispatcherPriority.Background);
}
