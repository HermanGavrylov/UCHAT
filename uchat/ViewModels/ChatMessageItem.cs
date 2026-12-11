using uchat.Models;

namespace uchat.ViewModels;

public sealed class ChatMessageItem
{
    public ChatMessageItem(ChatMessage message, long myUserId)
    {
        Seq = message.Seq;
        SenderName = message.SenderName;
        Text = message.Text;
        Time = message.CreatedAt.ToLocalTime().ToString("HH:mm");
        IsMine = message.SenderId == myUserId;
    }

    public long Seq { get; }
    public string SenderName { get; }
    public string Text { get; }
    public string Time { get; }
    public bool IsMine { get; }
}