using System.Collections.Specialized;
using Avalonia.Controls;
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

    // Follow the view model so we always listen to the current chat's messages, and stop
    // listening to the old one (no lingering subscription when you leave a chat).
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

    // New message (sent, received or loaded from history): jump to the bottom.
    // Posted so the scroll happens after the new bubble has been laid out.
    private void OnMessagesChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.Action == NotifyCollectionChangedAction.Add)
            ScrollToEndLater();
    }

    private void ScrollToEndLater() =>
        Dispatcher.UIThread.Post(() => MessagesScroll.ScrollToEnd(), DispatcherPriority.Background);
}
