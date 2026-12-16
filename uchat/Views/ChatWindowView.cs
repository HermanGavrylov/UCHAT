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

    private void ScrollToEndLater() =>
        Dispatcher.UIThread.Post(() => MessagesScroll.ScrollToEnd(), DispatcherPriority.Background);
}