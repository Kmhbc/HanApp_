using System.ComponentModel.DataAnnotations;

namespace IskoFind.Models.Entities;

public class ConversationParticipant
{
    [Key]
    public int ConversationParticipantId { get; set; }

    public int ConversationId { get; set; }

    [Required]
    public string UserId { get; set; } = string.Empty;

    public DateTime JoinedAt { get; set; } = DateTime.UtcNow;

    /// <summary>
    /// UTC timestamp when this participant last viewed the thread; messages sent after this time are unread.
    /// </summary>
    public DateTime? LastReadAt { get; set; }

    /// <summary>
    /// Per-participant unread flag enabling fast unread-conversation badge counts.
    /// </summary>
    public bool HasUnread { get; set; } = false;

    public Conversation Conversation { get; set; } = null!;

    public ApplicationUser User { get; set; } = null!;
}