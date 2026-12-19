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
    private const long MaxUploadSize = 25 * 1024 * 1024;
    private const string RecentTab = "Recent";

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
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Subtitle))]
    private string _membersText = string.Empty;

    [ObservableProperty] private bool _isSending;
    [ObservableProperty] private bool _isEmojiPanelOpen;
    [ObservableProperty] private int _draftCaretIndex;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty))]
    private bool _isLoadingHistory = true;

    [ObservableProperty] private bool _isSearchOpen;
    [ObservableProperty] private string _searchQuery = string.Empty;
    [ObservableProperty] private string _searchSummary = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsStickerTab))]
    [NotifyPropertyChangedFor(nameof(IsEmojiTab))]
    [NotifyPropertyChangedFor(nameof(IsRecentEmpty))]
    private string _selectedEmojiTab = RecentTab;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsRecentEmpty))]
    private IReadOnlyList<string> _shownEmojis = RecentEmojis.Items.ToList();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsViewerOpen))]
    private Bitmap? _viewerImage;

    [ObservableProperty] private string _viewerStatus = string.Empty;
    [ObservableProperty] private bool _isViewerVisible;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEditing))]
    private ChatMessageItem? _editingMessage;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanUpload))]
    private bool _isUploading;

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
        if (ShownEmojis.Count == 0)
            SelectEmojiTab(EmojiCategory.All[0].Name);

        _ = RefreshAsync();
    }

    public Func<string, Task<string?>>? AskSavePath { get; set; }

    public long ConversationId => _conversation.ConversationId;
    public string Title => _conversation.Title;
    public string Initial => _conversation.Initial;
    public string Subtitle => IsGroup ? MembersText : "Conversation";
    public bool IsGroup => _conversation.IsGroup;
    public ObservableCollection<ChatMessageItem> Messages { get; } = new();
    public bool IsEditing => EditingMessage is not null;
    public bool CanUpload => !IsUploading;
    public bool IsEmpty => !IsLoadingHistory && Messages.Count == 0;
    public bool IsViewerOpen => ViewerImage is not null;

    public IReadOnlyList<EmojiCategory> EmojiCategories => EmojiCategory.All;
    public IReadOnlyList<Sticker> Stickers => Sticker.All;
    public bool IsStickerTab => SelectedEmojiTab == nameof(Stickers);
    public bool IsEmojiTab => !IsStickerTab;
    public bool IsRecentEmpty => SelectedEmojiTab == RecentTab && ShownEmojis.Count == 0;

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
            StatusMessage = FriendlyError.For(ex, "load the messages");
        }
        finally
        {
            IsLoadingHistory = false;
            OnPropertyChanged(nameof(IsEmpty));
        }
    }

    [RelayCommand]
    private async Task Send()
    {
        string text = Draft.Trim();
        if (text.Length == 0 || IsSending) return;

        ChatMessageItem? editing = EditingMessage;
        Draft = string.Empty;
        EditingMessage = null;
        IsEmojiPanelOpen = false;
        StatusMessage = string.Empty;
        IsSending = true;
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
            StatusMessage = FriendlyError.For(ex, editing is null ? "send the message" : "edit the message");
        }
        finally
        {
            IsSending = false;
        }
    }

    public Task SendPictureAsync(string path)
    {
        if (!PictureTypes.TryGetValue(Path.GetExtension(path), out string? contentType))
        {
            StatusMessage = "Only PNG, JPG, GIF, BMP and WEBP pictures can be sent.";
            return Task.CompletedTask;
        }

        return UploadAndSendAsync(path, contentType, ImageMessage.Format, "picture");
    }

    public Task SendFileAsync(string path) =>
        UploadAndSendAsync(path, "application/octet-stream", FileMessage.Format, "file");

    private async Task UploadAndSendAsync(string path, string contentType,
        Func<long, string> formatMessage, string what)
    {
        if (IsUploading) return;

        if (new FileInfo(path).Length > MaxUploadSize)
        {
            StatusMessage = $"That {what} is bigger than 25 MB.";
            return;
        }

        IsUploading = true;
        StatusMessage = $"Sending {what}...";
        try
        {
            JsonElement file = await _fileService.UploadAsync(_conversation.ConversationId, path, contentType);
            long fileId = file.GetProperty("id").GetInt64();

            ChatMessage message = await _chatService.SendMessageAsync(
                _conversation.ConversationId, formatMessage(fileId));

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
                StatusMessage = FriendlyError.For(ex, $"send the {what}");
        }
        finally
        {
            IsUploading = false;
        }
    }

    [RelayCommand]
    private async Task SendSticker(Sticker? sticker)
    {
        if (sticker is null) return;

        IsEmojiPanelOpen = false;
        StatusMessage = string.Empty;
        try
        {
            Show(await _chatService.SendMessageAsync(_conversation.ConversationId, sticker.MessageText));
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
            StatusMessage = FriendlyError.For(ex, "send the sticker");
        }
    }

    [RelayCommand]
    private async Task SaveFile(ChatMessageItem? item)
    {
        if (item is null || !item.CanSaveFile || AskSavePath is null) return;

        string? path = await AskSavePath(item.FileName);
        if (path is null || _disposed) return;

        item.SetSavingFile(true);
        item.SetFileStatus("Saving...");
        try
        {
            await _fileService.DownloadAsync(item.AttachedFileId, path);
            item.SetFileStatus("Saved");
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
            item.SetFileStatus("Couldn't save the file.");
        }
        finally
        {
            item.SetSavingFile(false);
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
    private void SelectEmojiTab(string tab)
    {
        SelectedEmojiTab = tab;

        if (tab == RecentTab)
            ShownEmojis = RecentEmojis.Items.ToList();
        else if (EmojiCategory.All.FirstOrDefault(c => c.Name == tab) is { } category)
            ShownEmojis = category.Emojis;
    }

    [RelayCommand]
    private void InsertEmoji(string emoji)
    {
        int caret = Math.Clamp(DraftCaretIndex, 0, Draft.Length);
        Draft = Draft.Insert(caret, emoji);
        DraftCaretIndex = caret + emoji.Length;
        RecentEmojis.Add(emoji);
    }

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
            StatusMessage = FriendlyError.For(ex, "delete the message");
        }
    }

    private void React(ChatMessageItem item, string emoji) => _ = ReactAsync(item, emoji);

    private async Task ReactAsync(ChatMessageItem item, string emoji)
    {
        if (item.IsDeleted) return;

        StatusMessage = string.Empty;
        try
        {
            ApplyChange(await _chatService.SetReactionAsync(
                _conversation.ConversationId, item.MessageId, emoji));
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
            StatusMessage = FriendlyError.For(ex, "update the reaction");
        }
    }

    [RelayCommand]
    private void ToggleSearch()
    {
        IsSearchOpen = !IsSearchOpen;
        if (!IsSearchOpen)
            SearchQuery = string.Empty;
    }

    partial void OnSearchQueryChanged(string value) => ApplySearch();

    private void ApplySearch()
    {
        string query = SearchQuery.Trim();
        int matches = 0;

        foreach (ChatMessageItem item in Messages)
        {
            bool isMatch = item.Matches(query);
            item.IsShown = isMatch;
            if (isMatch) matches++;
        }

        SearchSummary = query.Length == 0 ? string.Empty
            : matches == 0 ? "No messages found."
            : matches == 1 ? "1 message found."
            : $"{matches} messages found.";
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
            _me.UserId, StartEdit, Delete, React));
        LoadMembersIfUnknown(message.SenderId);
    }

    private void Add(ChatMessageItem item)
    {
        item.IsShown = item.Matches(SearchQuery.Trim());
        Messages.Add(item);
        OnPropertyChanged(nameof(IsEmpty));
        if (item.IsImage)
            _ = LoadPictureAsync(item);
        else if (item.IsFile)
            _ = LoadFileInfoAsync(item);
    }

    private async Task LoadFileInfoAsync(ChatMessageItem item)
    {
        try
        {
            FileDetails details = await _fileService.GetInfoAsync(item.AttachedFileId);
            if (!_disposed)
                item.SetFileInfo(details);
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
            item.SetFileStatus("Couldn't load the file.");
        }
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
                    Add(new ChatMessageItem(message, _me.UserId, StartEdit, Delete, React));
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
            case "reaction":
                existing?.ApplyReaction(change.Seq, change.ActorId, change.Text);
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
            AskSavePath = null;
        }
        base.Dispose(disposing);
    }
}