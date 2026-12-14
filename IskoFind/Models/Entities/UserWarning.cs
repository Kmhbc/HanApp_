using System.ComponentModel.DataAnnotations;

namespace IskoFind.Models.Entities;

public class UserWarning
{
    [Key]
    public int UserWarningId { get; set; }

    [Required]
    public string UserId { get; set; } = string.Empty;

    public string? IssuedByUserId { get; set; }

    [Required]
    [MaxLength(1000)]
    public string Message { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public ApplicationUser User { get; set; } = null!;

    public ApplicationUser? IssuedByUser { get; set; }
}