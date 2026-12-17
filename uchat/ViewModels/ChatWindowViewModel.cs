using System.Collections.ObjectModel;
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
    private readonly Action _onAddMembers;
    private readonly HashSet<long> _seenSeqs = new();
    private readonly Dictionary<long, string> _memberNames = new();
    private long _lastSeq;

    [ObservableProperty] private string _draft = string.Empty;
    [ObservableProperty] private string _statusMessage = string.Empty;
    [ObservableProperty] private string _membersText = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEditing))]
    private ChatMessageItem? _editingMessage;

    public ChatWindowViewModel(IChatService chatService, ConversationSummary conversation,
        AuthenticatedUser me, Action onBack, Action onAddMembers)
    {
        _chatService = chatService;
        _conversation = conversation;
        _me = me;
        _onBack = onBack;
        _onAddMembers = onAddMembers;
        _chatService.MessageReceived += OnMessageReceived;
        _chatService.MessageChanged += OnMessageChanged;
        _chatService.GroupMembersChanged += OnGroupMembersChanged;
        _ = RefreshAsync();
    }

    public string Title => _conversation.Title;
    public bool IsGroup => _conversation.IsGroup;
    public ObservableCollection<ChatMessageItem> Messages { get; } = new();
    public bool IsEditing => EditingMessage is not null;

    public async Task RefreshAsync()
    {
        if (IsGroup)
            await LoadMembersAsync();
        await LoadHistoryAsync();
    }

    private async Task LoadMembersAsync()
    {
        try
        {
            ApplyMembers(await _chatService.ListMembersAsync(_conversation.ConversationId));
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
        }
    }

    private void ApplyMembers(GroupMembers members)
    {
        _memberNames.Clear();
        foreach (UserSummary member in members.Members)
            _memberNames[member.UserId] = member.Username;

        MembersText = $"{members.Members.Count} members: " +
            string.Join(", ", members.Members.Select(m => m.UserId == _me.UserId ? "you" : m.Username));

        foreach (ChatMessageItem item in Messages)
            item.UpdateSenderName(SenderNameFor(item.SenderId));
    }

    private string SenderNameFor(long senderId)
    {
        if (senderId == _me.UserId) return "You";
        if (!IsGroup) return _conversation.Title;
        return _memberNames.TryGetValue(senderId, out string? name) ? name : $"User {senderId}";
    }

    // A message from someone we don't know yet means the member list is stale.
    private void LoadMembersIfUnknown(long senderId)
    {
        if (IsGroup && senderId != _me.UserId && !_memberNames.ContainsKey(senderId))
            _ = LoadMembersAsync();
    }

    private async Task LoadHistoryAsync()
    {
        try
        {
            var history = await _chatService.GetHistoryAsync(_conversation.ConversationId, _lastSeq);
            foreach (ChatChange change in history) ApplyChange(change);
            StatusMessage = string.Empty;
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
        if (text.Length == 0) return;

        ChatMessageItem? editing = EditingMessage;
        Draft = string.Empty;
        EditingMessage = null;
        StatusMessage = string.Empty;
        try
        {
            if (editing is null)
                Show(await _chatService.SendMessageAsync(_conversation.ConversationId, text));
            else
                ApplyChange(await _chatService.EditMessageAsync(
                    _conversation.ConversationId, editing.MessageId, text));
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
            Draft = text;
            EditingMessage = editing;
            StatusMessage = editing is null ? "Message not sent." : "Couldn't edit the message.";
        }
    }

    [RelayCommand]
    private void CancelEdit() { EditingMessage = null; Draft = string.Empty; }

    private void StartEdit(ChatMessageItem item)
    {
        if (!item.CanChange) return;
        EditingMessage = item;
        Draft = item.Text;
    }

    private void Delete(ChatMessageItem item) { if (item.CanChange) _ = DeleteAsync(item); }

    private async Task DeleteAsync(ChatMessageItem item)
    {
        if (EditingMessage == item) CancelEdit();
        StatusMessage = string.Empty;
        try
        {
            ApplyChange(await _chatService.DeleteMessageAsync(_conversation.ConversationId, item.MessageId));
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
            StatusMessage = "Couldn't delete the message.";
        }
    }

    [RelayCommand]
    private void Back() => _onBack();

    [RelayCommand]
    private void AddMembers() => _onAddMembers();

    private void OnGroupMembersChanged(object? sender, GroupMembers members)
    {
        if (members.ConversationId == _conversation.ConversationId)
            Dispatcher.UIThread.Post(() => ApplyMembers(members));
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
        if (!_seenSeqs.Add(message.Seq)) return;
        _lastSeq = Math.Max(_lastSeq, message.Seq);
        Messages.Add(new ChatMessageItem(message with { SenderName = SenderNameFor(message.SenderId) },
            _me.UserId, StartEdit, Delete));
        LoadMembersIfUnknown(message.SenderId);
    }

    private void ApplyChange(ChatChange change)
    {
        if (!_seenSeqs.Add(change.Seq)) return;
        _lastSeq = Math.Max(_lastSeq, change.Seq);

        ChatMessageItem? existing = Messages.FirstOrDefault(m => m.MessageId == change.MessageId);

        switch (change.ChangeType)
        {
            case "create":
                {
                    if (existing is not null || change.Text is null) return;
                    var message = new ChatMessage(change.Seq, change.MessageId, change.ConversationId,
                        change.ActorId, SenderNameFor(change.ActorId), change.Text, change.CreatedAt);
                    Messages.Add(new ChatMessageItem(message, _me.UserId, StartEdit, Delete));
                    LoadMembersIfUnknown(change.ActorId);
                    break;
                }
            case "edit":
                existing?.ApplyEdit(change.Seq, change.Text ?? string.Empty);
                break;
            case "delete":
                existing?.ApplyDelete(change.Seq);
                if (existing is not null && EditingMessage == existing) CancelEdit();
                break;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _chatService.MessageReceived -= OnMessageReceived;
            _chatService.MessageChanged -= OnMessageChanged;
            _chatService.GroupMembersChanged -= OnGroupMembersChanged;
        }
        base.Dispose(disposing);
    }
}