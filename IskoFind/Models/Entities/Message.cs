using System.ComponentModel.DataAnnotations;

namespace IskoFind.Models.Entities;

public class Message
{
    [Key]
    public int MessageId { get; set; }

    public int ConversationId { get; set; }

    /// <summary>
    /// Nullable to allow system-generated audit/handover messages without an AspNetUsers foreign key.
    /// </summary>
    public string? SenderId { get; set; }

    public bool IsSystemMessage { get; set; } = false;

    [Required]
    [MaxLength(2000)]
    public string MessageContent { get; set; } = string.Empty;

    public DateTime SentAt { get; set; } = DateTime.UtcNow;

    public Conversation Conversation { get; set; } = null!;

    public ApplicationUser? Sender { get; set; }
}