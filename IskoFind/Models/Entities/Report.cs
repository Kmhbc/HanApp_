using System.ComponentModel.DataAnnotations;

namespace IskoFind.Models.Entities;

public class Report
{
    [Key]
    public int ReportId { get; set; }

    public int ItemId { get; set; }

    [Required]
    public string ReporterId { get; set; } = string.Empty;

    [Required]
    [MaxLength(150)]
    public string Reason { get; set; } = string.Empty;

    [MaxLength(1000)]
    public string? Description { get; set; }

    /// <summary>
    /// Report review state: "Pending", "Reviewed", or "Dismissed".
    /// </summary>
    [Required]
    [MaxLength(30)]
    public string Status { get; set; } = "Pending";

    public string? ReviewedByUserId { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public DateTime? ResolvedAt { get; set; }

    public Item Item { get; set; } = null!;

    public ApplicationUser Reporter { get; set; } = null!;

    public ApplicationUser? ReviewedByUser { get; set; }
}