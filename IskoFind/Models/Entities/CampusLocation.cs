using System.ComponentModel.DataAnnotations;

namespace IskoFind.Models.Entities;

public class CampusLocation
{
    [Key]
    public int CampusLocationId { get; set; }

    [Required]
    [MaxLength(150)]
    public string Campus { get; set; } = string.Empty;

    [Required]
    [MaxLength(150)]
    public string LocationName { get; set; } = string.Empty;

    public bool IsActive { get; set; } = true;
}