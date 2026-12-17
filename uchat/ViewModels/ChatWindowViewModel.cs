using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Text.Json;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using uchat.Models;
using uchat.Services;

namespace uchat.ViewModels;

public partial class ChatWindowViewModel : ViewModelBase, IRefreshable
{
    private const long MaxPictureSize = 25 * 1024 * 1024;

    private static readonly Dictionary<string, string> PictureTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        [".png"] = "image/png",
        [".jpg"] = "image/jpeg",
        [".jpeg"] = "image/jpeg",
        [".gif"] = "image/gif",
        [".bmp"] = "image/bmp",
        [".webp"] = "image/webp",
    };

    private readonly IChatService _chatService;
    private readonly IFileService _fileService;
    private readonly ImageCache _imageCache;
    private readonly ConversationSummary _conversation;
    private readonly AuthenticatedUser _me;
    private readonly Action _onBack;
    private readonly Action _onAddMembers;
    private readonly HashSet<long> _seenSeqs = new();
    private readonly Dictionary<long, string> _memberNames = new();
    private long _lastSeq;
    private bool _disposed;

    [ObservableProperty] private string _draft = string.Empty;
    [ObservableProperty] private string _statusMessage = string.Empty;
    [ObservableProperty] private string _membersText = string.Empty;
    [ObservableProperty] private bool _isEmojiPanelOpen;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsViewerOpen))]
    private Bitmap? _viewerImage;

    [ObservableProperty] private string _viewerStatus = string.Empty;
    [ObservableProperty] private bool _isViewerVisible;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEditing))]
    private ChatMessageItem? _editingMessage;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanSendPicture))]
    private bool _isSendingPicture;

    public ChatWindowViewModel(IChatService chatService, IFileService fileService, ImageCache imageCache,
        ConversationSummary conversation, AuthenticatedUser me, Action onBack, Action onAddMembers)
    {
        _chatService = chatService;
        _fileService = fileService;
        _imageCache = imageCache;
        _conversation = conversation;
        _me = me;
        _onBack = onBack;
        _onAddMembers = onAddMembers;
        _chatService.MessageReceived += OnMessageReceived;
        _chatService.MessageChanged += OnMessageChanged;
        _chatService.GroupMembersChanged += OnGroupMembersChanged;
        _ = RefreshAsync();
    }

    public long ConversationId => _conversation.ConversationId;
    public string Title => _conversation.Title;
    public bool IsGroup => _conversation.IsGroup;
    public ObservableCollection<ChatMessageItem> Messages { get; } = new();
    public bool IsEditing => EditingMessage is not null;
    public bool CanSendPicture => !IsSendingPicture;
    public bool IsViewerOpen => ViewerImage is not null;

    public IReadOnlyList<string> Emojis { get; } =
    [
        "😀", "😂", "😊", "😍", "😎", "🤔", "😢", "😡",
        "👍", "👎", "👏", "🙏", "💪", "👋", "🤝", "✌️",
        "❤️", "🔥", "🎉", "✅", "❌", "⭐", "☕", "🍕",
    ];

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
        IsEmojiPanelOpen = false;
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

    public async Task SendPictureAsync(string path)
    {
        if (IsSendingPicture) return;

        if (!PictureTypes.TryGetValue(Path.GetExtension(path), out string? contentType))
        {
            StatusMessage = "Only PNG, JPG, GIF, BMP and WEBP pictures can be sent.";
            return;
        }

        if (new FileInfo(path).Length > MaxPictureSize)
        {
            StatusMessage = "That picture is bigger than 25 MB.";
            return;
        }

        IsSendingPicture = true;
        StatusMessage = "Sending picture...";
        try
        {
            JsonElement file = await _fileService.UploadAsync(_conversation.ConversationId, path, contentType);
            long fileId = file.GetProperty("id").GetInt64();

            ChatMessage message = await _chatService.SendMessageAsync(
                _conversation.ConversationId, ImageMessage.Format(fileId));

            if (!_disposed)
            {
                Show(message);
                StatusMessage = string.Empty;
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
            if (!_disposed)
                StatusMessage = "Couldn't send the picture.";
        }
        finally
        {
            IsSendingPicture = false;
        }
    }

    [RelayCommand]
    private async Task OpenPicture(ChatMessageItem? item)
    {
        if (item is null || !item.IsImage) return;

        CloseViewer();
        IsViewerVisible = true;
        ViewerStatus = "Loading...";
        try
        {
            Bitmap bitmap = await _imageCache.LoadFullAsync(item.ImageFileId);

            if (_disposed || !IsViewerVisible)
            {
                bitmap.Dispose();
                return;
            }

            ViewerImage = bitmap;
            ViewerStatus = string.Empty;
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
            ViewerStatus = "Couldn't open the picture.";
        }
    }

    [RelayCommand]
    private void CloseViewer()
    {
        IsViewerVisible = false;
        ViewerStatus = string.Empty;
        Bitmap? old = ViewerImage;
        ViewerImage = null;
        old?.Dispose();
    }

    [RelayCommand]
    private void ToggleEmojiPanel() => IsEmojiPanelOpen = !IsEmojiPanelOpen;

    [RelayCommand]
    private void InsertEmoji(string emoji) => Draft += emoji;

    [RelayCommand]
    private void CancelEdit() { EditingMessage = null; Draft = string.Empty; }

    private void StartEdit(ChatMessageItem item)
    {
        if (!item.CanEdit) return;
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
        if (_disposed || !_seenSeqs.Add(message.Seq)) return;
        _lastSeq = Math.Max(_lastSeq, message.Seq);
        Add(new ChatMessageItem(message with { SenderName = SenderNameFor(message.SenderId) },
            _me.UserId, StartEdit, Delete));
        LoadMembersIfUnknown(message.SenderId);
    }

    private void Add(ChatMessageItem item)
    {
        Messages.Add(item);
        if (item.IsImage)
            _ = LoadPictureAsync(item);
    }

    private async Task LoadPictureAsync(ChatMessageItem item)
    {
        try
        {
            var bitmap = await _imageCache.LoadAsync(item.ImageFileId);
            if (_disposed)
                bitmap.Dispose();
            else
                item.SetImage(bitmap);
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
            item.SetImageFailed();
        }
    }

    private void ApplyChange(ChatChange change)
    {
        if (_disposed || !_seenSeqs.Add(change.Seq)) return;
        _lastSeq = Math.Max(_lastSeq, change.Seq);

        ChatMessageItem? existing = Messages.FirstOrDefault(m => m.MessageId == change.MessageId);

        switch (change.ChangeType)
        {
            case "create":
                {
                    if (existing is not null || change.Text is null) return;
                    var message = new ChatMessage(change.Seq, change.MessageId, change.ConversationId,
                        change.ActorId, SenderNameFor(change.ActorId), change.Text, change.CreatedAt);
                    Add(new ChatMessageItem(message, _me.UserId, StartEdit, Delete));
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
            _disposed = true;
            _chatService.MessageReceived -= OnMessageReceived;
            _chatService.MessageChanged -= OnMessageChanged;
            _chatService.GroupMembersChanged -= OnGroupMembersChanged;

            foreach (ChatMessageItem item in Messages)
                item.Dispose();

            ViewerImage?.Dispose();
            ViewerImage = null;
        }
        base.Dispose(disposing);
    }
}