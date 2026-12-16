
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using uchat.Models;

namespace uchat.ViewModels;

public sealed class ChatMessageItem : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    public long Seq { get; private set; }
    public long MessageId { get; }
    public long ConversationId { get; }
    public long SenderId { get; }
    public bool IsMine { get; }

    public string Time { get; }

    private string _senderName;
    public string SenderName
    {
        get => _senderName;
        private set => SetProperty(ref _senderName, value);
    }

    private string _text;
    public string Text
    {
        get => _text;
        private set => SetProperty(ref _text, value);
    }

    private bool _isEdited;
    public bool IsEdited
    {
        get => _isEdited;
        private set => SetProperty(ref _isEdited, value);
    }

    private bool _isDeleted;
    public bool IsDeleted
    {
        get => _isDeleted;
        private set
        {
            SetProperty(ref _isDeleted, value);
            OnPropertyChanged(nameof(CanChange));
        }
    }

    /// <summary>Only the author can edit or delete, and not after it is deleted.</summary>
    public bool CanChange => IsMine && !IsDeleted;

    public ICommand EditCommand { get; }
    public ICommand DeleteCommand { get; }

    public ChatMessageItem(
        ChatMessage message,
        long currentUserId,
        Action<ChatMessageItem> onEdit,
        Action<ChatMessageItem> onDelete)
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
    }

    public void ApplyEdit(long sequence, string newText)
    {
        if (sequence <= Seq || IsDeleted)
            return;

        Seq = sequence;
        Text = newText;
        IsEdited = true;

        OnPropertyChanged(nameof(Seq));
    }

    public void ApplyDelete(long sequence)
    {
        if (sequence <= Seq || IsDeleted)
            return;

        Seq = sequence;
        Text = "This message was deleted";
        IsDeleted = true;

        OnPropertyChanged(nameof(Seq));
    }

    private void SetProperty<T>(
        ref T field,
        T value,
        [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
            return;

        field = value;
        OnPropertyChanged(propertyName);
    }

    private void OnPropertyChanged(
        [CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(
            this,
            new PropertyChangedEventArgs(propertyName));
    }
}
