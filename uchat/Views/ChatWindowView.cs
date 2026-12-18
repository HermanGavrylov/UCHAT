using System.Collections.Specialized;
using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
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
        {
            _viewModel.Messages.CollectionChanged -= OnMessagesChanged;
            _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
            _viewModel.AskSavePath = null;
        }

        _viewModel = DataContext as ChatWindowViewModel;

        if (_viewModel is not null)
        {
            _viewModel.Messages.CollectionChanged += OnMessagesChanged;
            _viewModel.PropertyChanged += OnViewModelPropertyChanged;
            _viewModel.AskSavePath = AskSavePathAsync;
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

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ChatWindowViewModel.IsSearchOpen) && _viewModel?.IsSearchOpen == true)
            Dispatcher.UIThread.Post(() => SearchBox.Focus(), DispatcherPriority.Background);
    }

    private async void OnSendPictureClick(object? sender, RoutedEventArgs e)
    {
        if (_viewModel is null || TopLevel.GetTopLevel(this) is not { } topLevel)
            return;

        IReadOnlyList<IStorageFile> files = await topLevel.StorageProvider.OpenFilePickerAsync(
            new FilePickerOpenOptions
            {
                Title = "Choose a picture",
                AllowMultiple = false,
                FileTypeFilter = [FilePickerFileTypes.ImageAll]
            });

        string? path = files.Count > 0 ? files[0].TryGetLocalPath() : null;

        foreach (IStorageFile file in files)
            file.Dispose();

        if (path is not null)
            await _viewModel.SendPictureAsync(path);
    }

    private async void OnSendFileClick(object? sender, RoutedEventArgs e)
    {
        if (_viewModel is null || TopLevel.GetTopLevel(this) is not { } topLevel)
            return;

        IReadOnlyList<IStorageFile> files = await topLevel.StorageProvider.OpenFilePickerAsync(
            new FilePickerOpenOptions
            {
                Title = "Choose a file",
                AllowMultiple = false
            });

        string? path = files.Count > 0 ? files[0].TryGetLocalPath() : null;

        foreach (IStorageFile file in files)
            file.Dispose();

        if (path is not null)
            await _viewModel.SendFileAsync(path);
    }

    private async Task<string?> AskSavePathAsync(string suggestedName)
    {
        if (TopLevel.GetTopLevel(this) is not { } topLevel)
            return null;

        using IStorageFile? file = await topLevel.StorageProvider.SaveFilePickerAsync(
            new FilePickerSaveOptions
            {
                Title = "Save file",
                SuggestedFileName = suggestedName,
                ShowOverwritePrompt = true
            });

        return file?.TryGetLocalPath();
    }

    private void ScrollToEndLater() =>
        Dispatcher.UIThread.Post(() => MessagesScroll.ScrollToEnd(), DispatcherPriority.Background);
}