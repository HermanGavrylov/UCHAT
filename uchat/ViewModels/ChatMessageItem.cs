using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;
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

public sealed class ChatMessageItem : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    private readonly Dictionary<long, string> _userReactions = new();
    private readonly long _currentUserId;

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
            if (SetProperty(ref _isDeleted, value))
                OnPropertyChanged(nameof(CanChange));
        }
    }

    public ObservableCollection<ReactionSummary> Reactions { get; } = new();

    public bool HasReactions => Reactions.Count > 0;

    public bool CanChange => IsMine && !IsDeleted;

    public ICommand EditCommand { get; }
    public ICommand DeleteCommand { get; }
    public ICommand ReactCommand { get; }

    public ChatMessageItem(
        ChatMessage message,
        long currentUserId,
        Action<ChatMessageItem> onEdit,
        Action<ChatMessageItem> onDelete,
        Action<ChatMessageItem, string> onReact)
    {
        _currentUserId = currentUserId;

        EditCommand = new RelayCommand(() => onEdit(this));
        DeleteCommand = new RelayCommand(() => onDelete(this));
        ReactCommand = new RelayCommand<string>(
            emoji =>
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
    }

    public void ApplyReaction(
        long sequence,
        long actorId,
        string? emoji)
    {
        if (sequence <= Seq || IsDeleted)
            return;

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

        var grouped = _userReactions
            .GroupBy(pair => pair.Value)
            .OrderBy(group => group.Key);

        foreach (var group in grouped)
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

        _userReactions.Clear();
        Reactions.Clear();
        OnPropertyChanged(nameof(HasReactions));
        OnPropertyChanged(nameof(Seq));
    }

    private bool SetProperty<T>(
        ref T field,
        T value,
        [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
            return false;

        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }

    private void OnPropertyChanged(
        [CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(
            this,
            new PropertyChangedEventArgs(propertyName));
    }
}