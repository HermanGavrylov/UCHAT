using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using System.Windows.Input;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.Input;
using uchat.Models;

namespace uchat.ViewModels;

public sealed record ReactionSummary(
    string Emoji,
    int Count,
    bool IsMine)
{
    public bool ShowCount => Count > 1;
}

public sealed class ChatMessageItem : INotifyPropertyChanged, IDisposable
{
    private const double NormalTextSize = 15;
    private const double BigEmojiSize = 36;
    private const int MaxBigEmojis = 3;

    public event PropertyChangedEventHandler? PropertyChanged;

    private readonly Dictionary<long, string> _userReactions = new();
    private readonly long _currentUserId;

    public long Seq { get; private set; }
    public long MessageId { get; }
    public long ConversationId { get; }
    public long SenderId { get; }
    public bool IsMine { get; }
    public string Time { get; }

    public long ImageFileId { get; }
    public long AttachedFileId { get; }
    public Sticker? Sticker { get; }

    private string _senderName;
    public string SenderName { get => _senderName; private set => SetProperty(ref _senderName, value); }

    private string _text;
    public string Text
    {
        get => _text;
        private set
        {
            SetProperty(ref _text, value);
            OnPropertyChanged(nameof(TextSize));
        }
    }

    public double TextSize => IsOnlyEmoji(Text) ? BigEmojiSize : NormalTextSize;

    private bool _isEdited;
    public bool IsEdited { get => _isEdited; private set => SetProperty(ref _isEdited, value); }

    private bool _isDeleted;
    public bool IsDeleted
    {
        get => _isDeleted;
        private set
        {
            SetProperty(ref _isDeleted, value);
            OnPropertyChanged(nameof(CanChange));
            OnPropertyChanged(nameof(CanEdit));
            OnPropertyChanged(nameof(IsImage));
            OnPropertyChanged(nameof(IsFile));
            OnPropertyChanged(nameof(IsSticker));
            OnPropertyChanged(nameof(IsPlainText));
            OnPropertyChanged(nameof(CanSaveFile));
        }
    }

    private readonly bool _isPicture;
    private readonly bool _isAttachment;

    public bool IsImage => _isPicture && !IsDeleted;

    public bool IsFile => _isAttachment && !IsDeleted;

    public bool IsSticker => Sticker is not null && !IsDeleted;

    public bool IsPlainText => !_isPicture && !_isAttachment && Sticker is null && !IsDeleted;

    private Bitmap? _image;
    public Bitmap? Image
    {
        get => _image;
        private set
        {
            SetProperty(ref _image, value);
            OnPropertyChanged(nameof(HasImage));
        }
    }

    public bool HasImage => Image is not null;

    private string _imageStatus = "Loading picture...";
    public string ImageStatus { get => _imageStatus; private set => SetProperty(ref _imageStatus, value); }

    private string _fileName = "File";
    public string FileName { get => _fileName; private set => SetProperty(ref _fileName, value); }

    private string _fileStatus = "Loading...";
    public string FileStatus { get => _fileStatus; private set => SetProperty(ref _fileStatus, value); }

    private bool _hasFileInfo;
    private bool _isSavingFile;

    public bool CanSaveFile => IsFile && _hasFileInfo && !_isSavingFile;

    private bool _isShown = true;
    public bool IsShown { get => _isShown; set => SetProperty(ref _isShown, value); }

    public bool CanChange => IsMine && !IsDeleted;

    public bool CanEdit => CanChange && IsPlainText;

    public ObservableCollection<ReactionSummary> Reactions { get; } = new();

    public bool HasReactions => Reactions.Count > 0;

    public ICommand EditCommand { get; }
    public ICommand DeleteCommand { get; }
    public ICommand ReactCommand { get; }

    public ChatMessageItem(ChatMessage message, long currentUserId,
        Action<ChatMessageItem> onEdit, Action<ChatMessageItem> onDelete,
        Action<ChatMessageItem, string> onReact)
    {
        _currentUserId = currentUserId;

        EditCommand = new RelayCommand(() => onEdit(this));
        DeleteCommand = new RelayCommand(() => onDelete(this));
        ReactCommand = new RelayCommand<string>(emoji =>
        {
            if (!IsDeleted && !string.IsNullOrEmpty(emoji))
                onReact(this, emoji);
        });

        Seq = message.Seq;
        MessageId = message.MessageId;
        ConversationId = message.ConversationId;
        SenderId = message.SenderId;
        IsMine = message.SenderId == currentUserId;
        _senderName = message.SenderName;
        _text = message.Text;
        Time = message.CreatedAt.ToLocalTime().ToString("HH:mm");

        if (ImageMessage.TryParse(message.Text, out long imageId))
        {
            _isPicture = true;
            ImageFileId = imageId;
        }
        else if (FileMessage.TryParse(message.Text, out long fileId))
        {
            _isAttachment = true;
            AttachedFileId = fileId;
        }
        else if (Sticker.FromMessage(message.Text) is { } sticker)
        {
            Sticker = sticker;
        }
    }

    public void UpdateSenderName(string senderName) => SenderName = senderName;

    public void SetImage(Bitmap bitmap)
    {
        if (IsDeleted)
        {
            bitmap.Dispose();
            return;
        }

        Image?.Dispose();
        Image = bitmap;
    }

    public void SetImageFailed() => ImageStatus = "Couldn't load the picture.";

    public void SetFileInfo(FileDetails details)
    {
        FileName = details.FileName;
        FileStatus = FileMessage.FormatSize(details.Size);
        _hasFileInfo = true;
        OnPropertyChanged(nameof(CanSaveFile));
    }

    public void SetFileStatus(string status) => FileStatus = status;

    public void SetSavingFile(bool isSaving)
    {
        _isSavingFile = isSaving;
        OnPropertyChanged(nameof(CanSaveFile));
    }

    public void ApplyReaction(long sequence, long actorId, string? emoji)
    {
        if (sequence <= Seq || IsDeleted) return;
        Seq = sequence;

        if (string.IsNullOrEmpty(emoji))
            _userReactions.Remove(actorId);
        else
            _userReactions[actorId] = emoji;

        RebuildReactions();
        OnPropertyChanged(nameof(Seq));
    }

    private void RebuildReactions()
    {
        Reactions.Clear();

        foreach (var group in _userReactions.GroupBy(pair => pair.Value).OrderBy(group => group.Key))
        {
            Reactions.Add(new ReactionSummary(
                group.Key,
                group.Count(),
                group.Any(pair => pair.Key == _currentUserId)));
        }

        OnPropertyChanged(nameof(HasReactions));
    }

    public void ApplyEdit(long sequence, string newText)
    {
        if (sequence <= Seq || IsDeleted) return;
        Seq = sequence; Text = newText; IsEdited = true;
        OnPropertyChanged(nameof(Seq));
    }

    public void ApplyDelete(long sequence)
    {
        if (sequence <= Seq || IsDeleted) return;
        Seq = sequence; Text = "This message was deleted"; IsDeleted = true;
        OnPropertyChanged(nameof(Seq));

        _userReactions.Clear();
        Reactions.Clear();
        OnPropertyChanged(nameof(HasReactions));

        Bitmap? old = Image;
        Image = null;
        old?.Dispose();
    }

    public void Dispose()
    {
        Bitmap? old = Image;
        Image = null;
        old?.Dispose();
    }

    public bool Matches(string query)
    {
        if (query.Length == 0)
            return true;

        string searchable = IsSticker ? Sticker!.Caption
            : IsFile ? FileName
            : IsPlainText ? Text
            : string.Empty;

        return searchable.Contains(query, StringComparison.CurrentCultureIgnoreCase) ||
            SenderName.Contains(query, StringComparison.CurrentCultureIgnoreCase);
    }

    private static bool IsOnlyEmoji(string text)
    {
        int count = 0;
        TextElementEnumerator elements = StringInfo.GetTextElementEnumerator(text.Trim());

        while (elements.MoveNext())
        {
            string element = elements.GetTextElement();

            if (string.IsNullOrWhiteSpace(element))
                continue;

            Rune first = element.EnumerateRunes().First();

            if (first.Value < 0x2190 || Rune.GetUnicodeCategory(first) != UnicodeCategory.OtherSymbol)
                return false;

            if (++count > MaxBigEmojis)
                return false;
        }

        return count > 0;
    }

    private void SetProperty<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        OnPropertyChanged(propertyName);
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
