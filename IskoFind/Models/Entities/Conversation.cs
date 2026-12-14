using System.ComponentModel.DataAnnotations;

namespace IskoFind.Models.Entities;

public class Conversation
{
    [Key]
    public int ConversationId { get; set; }

    public int ItemId { get; set; }

    [Required]
    public string InitiatorId { get; set; } = string.Empty;

    /// <summary>
    /// Handover verification state: "Awaiting ID Check", "Verified", or "Completed".
    /// </summary>
    [Required]
    [MaxLength(30)]
    public string HandoverStatus { get; set; } = "Awaiting ID Check";

    public bool IdConfirmedByPoster { get; set; } = false;

    public bool IsDisputed { get; set; } = false;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public Item Item { get; set; } = null!;

    public ApplicationUser Initiator { get; set; } = null!;

    public ICollection<ConversationParticipant> Participants { get; set; }
        = new List<ConversationParticipant>();

    public ICollection<Message> Messages { get; set; }
        = new List<Message>();

    public ICollection<Claim> Claims { get; set; }
        = new List<Claim>();
}