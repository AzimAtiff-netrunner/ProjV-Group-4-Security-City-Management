using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CmSecurityService.Models;

[Table("officer_role")]
public class OfficerRole
{
    [Key]
    [Column("officer_role_id")]
    public string OfficerRoleId { get; set; } = Guid.NewGuid().ToString();

    [Column("officer_id")]
    public string OfficerId { get; set; } = string.Empty;

    [Column("role_id")]
    public uint RoleId { get; set; }

    [Column("assigned_at")]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public DateTime AssignedAt { get; set; }

    [Column("revoked_at")]
    public DateTime? RevokedAt { get; set; }
}
