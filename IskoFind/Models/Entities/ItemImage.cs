using System.ComponentModel.DataAnnotations;

namespace IskoFind.Models.Entities;

public class ItemImage
{
    [Key]
    public int ImageId { get; set; }

    [Required]
    public int ItemId { get; set; }

    [Required]
    [MaxLength(500)]
    public string ImagePath { get; set; } = string.Empty;

    public DateTime UploadedAt { get; set; } = DateTime.UtcNow;

    public Item Item { get; set; } = null!;
}