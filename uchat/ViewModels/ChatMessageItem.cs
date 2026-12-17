using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.Input;
using uchat.Models;

namespace uchat.ViewModels;

public sealed class ChatMessageItem : INotifyPropertyChanged, IDisposable
{
    public event PropertyChangedEventHandler? PropertyChanged;

    public long Seq { get; private set; }
    public long MessageId { get; }
    public long ConversationId { get; }
    public long SenderId { get; }
    public bool IsMine { get; }
    public string Time { get; }

    public long ImageFileId { get; }

    private string _senderName;
    public string SenderName { get => _senderName; private set => SetProperty(ref _senderName, value); }

    private string _text;
    public string Text { get => _text; private set => SetProperty(ref _text, value); }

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
            OnPropertyChanged(nameof(IsPlainText));
        }
    }

    private bool _isPicture;

    public bool IsImage => _isPicture && !IsDeleted;

    public bool IsPlainText => !_isPicture && !IsDeleted;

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

    public bool CanChange => IsMine && !IsDeleted;

    public bool CanEdit => CanChange && !_isPicture;

    public ICommand EditCommand { get; }
    public ICommand DeleteCommand { get; }

    public ChatMessageItem(ChatMessage message, long currentUserId,
        Action<ChatMessageItem> onEdit, Action<ChatMessageItem> onDelete)
    {
        EditCommand = new RelayCommand(() => onEdit(this));
        DeleteCommand = new RelayCommand(() => onDelete(this));

        Seq = message.Seq;
        MessageId = message.MessageId;
        ConversationId = message.ConversationId;
        SenderId = message.SenderId;
        IsMine = message.SenderId == currentUserId;
        _senderName = message.SenderName;
        _text = message.Text;
        Time = message.CreatedAt.ToLocalTime().ToString("HH:mm");

        if (ImageMessage.TryParse(message.Text, out long fileId))
        {
            _isPicture = true;
            ImageFileId = fileId;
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

    private void SetProperty<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        OnPropertyChanged(propertyName);
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}