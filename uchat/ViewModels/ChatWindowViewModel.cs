using System.Collections.ObjectModel;
using System.Diagnostics;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using uchat.Models;
using uchat.Services;

namespace uchat.ViewModels;

public partial class ChatWindowViewModel : ViewModelBase
{
    private readonly IChatService _chatService;
    private readonly ConversationSummary _conversation;
    private readonly AuthenticatedUser _me;
    private readonly Action _onBack;
    private readonly HashSet<long> _seenSeqs = new();
    private long _lastSeq;


    [ObservableProperty] private string _draft = string.Empty;
    [ObservableProperty] private string _statusMessage = string.Empty;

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

        _chatService.MessageReceived += OnMessageReceived;
        _ = LoadHistoryAsync();
        _chatService.MessageChanged += OnMessageChanged;
    }

    public string Title => _conversation.Title;
    public ObservableCollection<ChatMessageItem> Messages { get; } = new();

    private async Task LoadHistoryAsync()
    {
        try
        {
            IReadOnlyList<ChatChange> history =
                await _chatService.GetHistoryAsync(
                    _conversation.ConversationId,
                    _lastSeq);

            foreach (ChatChange change in history)
                ApplyChange(change);
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
            StatusMessage = $"Couldn't load history: {ex.Message}";
        }
    }

    [RelayCommand]
    private async Task Send()
    {
        string text = Draft.Trim();
        if (text.Length == 0)
            return;

        Draft = string.Empty;
        StatusMessage = string.Empty;
        try
        {
            Show(await _chatService.SendMessageAsync(_conversation.ConversationId, text));
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
            Draft = text;
            StatusMessage = "Message not sent.";
        }
    }

    [RelayCommand]
    private void Back() => _onBack();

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
            _me.UserId));
    }

    private void ApplyChange(ChatChange change)
    {
        if (!_seenSeqs.Add(change.Seq))
            return;

        _lastSeq = Math.Max(_lastSeq, change.Seq);

        ChatMessageItem? existing = Messages.FirstOrDefault(
            message => message.MessageId == change.MessageId);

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

                    Messages.Add(new ChatMessageItem(message, _me.UserId));
                    break;
                }

            case "edit":
                existing?.ApplyEdit(change.Seq, change.Text ?? string.Empty);
                break;

            case "delete":
                existing?.ApplyDelete(change.Seq);
                break;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _chatService.MessageReceived -= OnMessageReceived;
            _chatService.MessageChanged -= OnMessageChanged;

        base.Dispose(disposing);
    }
}