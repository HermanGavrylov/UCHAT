using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Diagnostics;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using uchat.Models;
using uchat.Services;

namespace uchat.ViewModels;

public partial class ChatWindowViewModel : ViewModelBase, IRefreshable
{
    private readonly IChatService _chatService;
    private readonly ConversationSummary _conversation;
    private readonly AuthenticatedUser _me;
    private readonly Action _onBack;

    private readonly HashSet<long> _seenSeqs = new();
    private long _lastSeq;

    [ObservableProperty]
    private string _draft = string.Empty;

    [ObservableProperty]
    private string _statusMessage = string.Empty;

    [ObservableProperty]
    private bool _isLoadingHistory;

    [ObservableProperty]
    private bool _isSending;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEditing))]
    private ChatMessageItem? _editingMessage;

    public ChatWindowViewModel(
        IChatService chatService,
        ConversationSummary conversation,
        AuthenticatedUser me,
        Action onBack)
    {
        _chatService = chatService;
        _conversation = conversation;
        _me = me;
        _onBack = onBack;

        Messages.CollectionChanged += OnMessagesChanged;

        _chatService.MessageReceived += OnMessageReceived;
        _chatService.MessageChanged += OnMessageChanged;

        _ = LoadHistoryAsync();
    }

    public string Title => _conversation.Title;

    public string Initial =>
        string.IsNullOrWhiteSpace(Title)
            ? "?"
            : char.ToUpperInvariant(Title.Trim()[0]).ToString();

    public ObservableCollection<ChatMessageItem> Messages { get; } = new();

    public bool IsEditing => EditingMessage is not null;

    public bool IsEmpty => Messages.Count == 0;

    public bool ShowEmptyState => !IsLoadingHistory && IsEmpty;

    public Task RefreshAsync() => LoadHistoryAsync();

    private void OnMessagesChanged(
        object? sender,
        NotifyCollectionChangedEventArgs e)
    {
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(ShowEmptyState));
    }

    partial void OnIsLoadingHistoryChanged(bool value)
    {
        OnPropertyChanged(nameof(ShowEmptyState));
    }

    private async Task LoadHistoryAsync()
    {
        IsLoadingHistory = true;
        StatusMessage = string.Empty;

        try
        {
            var history = await _chatService.GetHistoryAsync(
                _conversation.ConversationId,
                _lastSeq);

            foreach (ChatChange change in history)
                ApplyChange(change);
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
            StatusMessage = "Couldn't load messages. Check your connection and try again.";
        }
        finally
        {
            IsLoadingHistory = false;
        }
    }

    [RelayCommand(AllowConcurrentExecutions = false)]
    private async Task Send()
    {
        string text = Draft.Trim();

        if (text.Length == 0 || IsSending)
            return;

        ChatMessageItem? editing = EditingMessage;

        IsSending = true;
        Draft = string.Empty;
        EditingMessage = null;
        StatusMessage = string.Empty;

        try
        {
            if (editing is null)
            {
                Show(await _chatService.SendMessageAsync(
                    _conversation.ConversationId,
                    text));
            }
            else
            {
                ApplyChange(await _chatService.EditMessageAsync(
                    _conversation.ConversationId,
                    editing.MessageId,
                    text));
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);

            Draft = text;
            EditingMessage = editing;

            StatusMessage = editing is null
                ? "Message not sent."
                : "Couldn't edit the message.";
        }
        finally
        {
            IsSending = false;
        }
    }

    [RelayCommand]
    private void CancelEdit()
    {
        EditingMessage = null;
        Draft = string.Empty;
    }

    private void StartEdit(ChatMessageItem item)
    {
        if (!item.CanChange)
            return;

        EditingMessage = item;
        Draft = item.Text;
    }

    private void Delete(ChatMessageItem item)
    {
        if (item.CanChange)
            _ = DeleteAsync(item);
    }

    private async Task DeleteAsync(ChatMessageItem item)
    {
        if (EditingMessage == item)
            CancelEdit();

        StatusMessage = string.Empty;

        try
        {
            ApplyChange(await _chatService.DeleteMessageAsync(
                _conversation.ConversationId,
                item.MessageId));
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
            StatusMessage = "Couldn't delete the message.";
        }
    }

    private void ReactAsync(ChatMessageItem item, string emoji)
    {
        _ = ReactAsyncInternal(item, emoji);
    }

    private async Task ReactAsyncInternal(ChatMessageItem item, string emoji)
    {
        if (item.IsDeleted)
            return;

        StatusMessage = string.Empty;

        try
        {
            ChatChange change = await _chatService.SetReactionAsync(
                _conversation.ConversationId,
                item.MessageId,
                emoji);

            Dispatcher.UIThread.Post(() => ApplyChange(change));
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);

            Dispatcher.UIThread.Post(() =>
            {
                StatusMessage = "Couldn't update the reaction.";
            });
        }
    }

    [RelayCommand]
    private void Back()
    {
        _onBack();
    }

    private void OnMessageReceived(object? sender, ChatMessage message)
    {
        if (message.ConversationId == _conversation.ConversationId)
            Dispatcher.UIThread.Post(() => Show(message));
    }

    private void OnMessageChanged(object? sender, ChatChange change)
    {
        if (change.ConversationId == _conversation.ConversationId)
            Dispatcher.UIThread.Post(() => ApplyChange(change));
    }

    private void Show(ChatMessage message)
    {
        if (!_seenSeqs.Add(message.Seq))
            return;

        _lastSeq = Math.Max(_lastSeq, message.Seq);

        string senderName = message.SenderId == _me.UserId
            ? "You"
            : _conversation.Title;

        Messages.Add(new ChatMessageItem(
            message with { SenderName = senderName },
            _me.UserId,
            StartEdit,
            Delete,
            ReactAsync));
    }

    private void ApplyChange(ChatChange change)
    {
        if (!_seenSeqs.Add(change.Seq))
            return;

        _lastSeq = Math.Max(_lastSeq, change.Seq);

        ChatMessageItem? existing = Messages.FirstOrDefault(
            m => m.MessageId == change.MessageId);

        switch (change.ChangeType)
        {
            case "create":
                {
                    if (existing is not null || change.Text is null)
                        return;

                    string senderName = change.ActorId == _me.UserId
                        ? "You"
                        : _conversation.Title;

                    var message = new ChatMessage(
                        change.Seq,
                        change.MessageId,
                        change.ConversationId,
                        change.ActorId,
                        senderName,
                        change.Text,
                        change.CreatedAt);

                    Messages.Add(new ChatMessageItem(
                        message,
                        _me.UserId,
                        StartEdit,
                        Delete,
                        ReactAsync));

                    break;
                }

            case "edit":
                existing?.ApplyEdit(
                    change.Seq,
                    change.Text ?? string.Empty);
                break;

            case "delete":
                existing?.ApplyDelete(change.Seq);

                if (existing is not null && EditingMessage == existing)
                    CancelEdit();

                break;

            case "reaction":
                existing?.ApplyReaction(
                    change.Seq,
                    change.ActorId,
                    change.Text);
                break;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Messages.CollectionChanged -= OnMessagesChanged;

            _chatService.MessageReceived -= OnMessageReceived;
            _chatService.MessageChanged -= OnMessageChanged;
        }

        base.Dispose(disposing);
    }
}