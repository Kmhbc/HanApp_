using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Identity;

namespace IskoFind.Models.Entities;

public class ApplicationUser : IdentityUser
{
    [Required]
    [MaxLength(150)]
    public string FullName { get; set; } = string.Empty;

    [MaxLength(30)]
    public string? StudentNumber { get; set; }

    /// <summary>
    /// Stable Microsoft Entra ID object identifier (oid claim) for resilient OIDC account linking.
    /// </summary>
    [MaxLength(64)]
    public string? EntraObjectId { get; set; }

    /// <summary>
    /// Microsoft Entra ID tenant identifier (tid claim).
    /// </summary>
    [MaxLength(64)]
    public string? EntraTenantId { get; set; }

    [MaxLength(150)]
    public string? Campus { get; set; }

    [MaxLength(150)]
    public string? College { get; set; }

    [MaxLength(150)]
    public string? ProgramYear { get; set; }

    [MaxLength(500)]
    public string? AvatarUrl { get; set; }

    public bool IsSuspended { get; set; } = false;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public ICollection<UserWarning> Warnings { get; set; } = new List<UserWarning>();
}