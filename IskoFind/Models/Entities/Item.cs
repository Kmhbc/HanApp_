using System.ComponentModel.DataAnnotations;

namespace IskoFind.Models.Entities;

public class Item
{
    [Key]
    public int ItemId { get; set; }

    [Required]
    public string UserId { get; set; } = string.Empty;

    /// <summary>
    /// Classification of the report: "lost" or "found".
    /// </summary>
    [Required]
    [MaxLength(20)]
    public string ItemType { get; set; } = "found";

    [Required]
    [MaxLength(150)]
    public string Title { get; set; } = string.Empty;

    [Required]
    [MaxLength(100)]
    public string Category { get; set; } = "Others";

    [Required]
    [MaxLength(2000)]
    public string Description { get; set; } = string.Empty;

    [Required]
    [MaxLength(1000)]
    public string IdentifyingFeatures { get; set; } = string.Empty;

    public DateTime DateOccurred { get; set; }

    [Required]
    [MaxLength(150)]
    public string Campus { get; set; } = "PUP Sta. Mesa (Main Campus)";

    [Required]
    [MaxLength(150)]
    public string Location { get; set; } = string.Empty;

    [MaxLength(250)]
    public string? SpecificSpot { get; set; }

    [MaxLength(250)]
    public string? CurrentCustody { get; set; }

    /// <summary>
    /// Private ownership-verification detail visible only to the poster and moderators.
    /// </summary>
    [MaxLength(500)]
    public string? SecretDetail { get; set; }

    public bool BlurSensitive { get; set; } = false;

    /// <summary>
    /// Lifecycle state: "Lost", "Found", "Pending Claim", or "Reunited".
    /// </summary>
    [Required]
    [MaxLength(30)]
    public string Status { get; set; } = "Found";

    /// <summary>
    /// Moderation state: "Active", "Pending Verification", "Flagged", or "Archived".
    /// </summary>
    [Required]
    [MaxLength(30)]
    public string ModerationStatus { get; set; } = "Active";

    [MaxLength(500)]
    public string? FlagReason { get; set; }

    public bool IsHidden { get; set; } = false;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public DateTime? UpdatedAt { get; set; }

    public ApplicationUser User { get; set; } = null!;

    public ICollection<ItemImage> Images { get; set; } = new List<ItemImage>();

    public ICollection<Favorite> Favorites { get; set; } = new List<Favorite>();

    public ICollection<Claim> Claims { get; set; } = new List<Claim>();

    public ICollection<Conversation> Conversations { get; set; } = new List<Conversation>();

    public ICollection<Report> Reports { get; set; } = new List<Report>();
}