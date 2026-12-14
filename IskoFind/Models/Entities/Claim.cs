using System.ComponentModel.DataAnnotations;

namespace IskoFind.Models.Entities;

public class Claim
{
    [Key]
    public int ClaimId { get; set; }

    public int ItemId { get; set; }

    [Required]
    public string ClaimantId { get; set; } = string.Empty;

    [Required]
    public string FinderId { get; set; } = string.Empty;

    public int? ConversationId { get; set; }

    [Required]
    [MaxLength(2000)]
    public string Explanation { get; set; } = string.Empty;

    [Required]
    [MaxLength(1000)]
    public string UniqueDetails { get; set; } = string.Empty;

    [Required]
    [MaxLength(250)]
    public string LostDateLocation { get; set; } = string.Empty;

    [MaxLength(30)]
    public string? SubmittedPupIdNumber { get; set; }

    [MaxLength(150)]
    public string? SubmittedPupIdName { get; set; }

    /// <summary>
    /// File path or storage URL for uploaded PUP ID or proof-of-ownership evidence.
    /// </summary>
    [MaxLength(500)]
    public string? ProofImagePath { get; set; }

    public bool IdVerifiedMatch { get; set; } = false;

    public bool IsDisputed { get; set; } = false;

    [MaxLength(500)]
    public string? DisputeReason { get; set; }

    /// <summary>
    /// Claim workflow state: "Pending", "Approved", "Rejected", or "Disputed".
    /// </summary>
    [Required]
    [MaxLength(30)]
    public string Status { get; set; } = "Pending";

    public bool FinderConfirmed { get; set; } = false;

    public bool ClaimantConfirmed { get; set; } = false;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public DateTime? ResolvedAt { get; set; }

    public Item Item { get; set; } = null!;

    public ApplicationUser Claimant { get; set; } = null!;

    public ApplicationUser Finder { get; set; } = null!;

    public Conversation? Conversation { get; set; }
}