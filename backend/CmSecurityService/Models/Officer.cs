using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CmSecurityService.Models;

[Table("officer")]
public class Officer
{
    [Key]
    [Column("officer_id")]
    public string OfficerId { get; set; } = Guid.NewGuid().ToString();

    [Column("user_id")]
    public string? UserId { get; set; }

    [Column("badge_number")]
    public string BadgeNumber { get; set; } = string.Empty;

    [Column("first_name")]
    public string FirstName { get; set; } = string.Empty;

    [Column("last_name")]
    public string LastName { get; set; } = string.Empty;

    [Column("rank_title")]
    public string? RankTitle { get; set; }

    [Column("phone")]
    public string? Phone { get; set; }

    [Column("email")]
    public string? Email { get; set; }

    [Column("hire_date")]
    public DateOnly? HireDate { get; set; }

    [Column("is_active")]
    public bool IsActive { get; set; } = true;

    [Column("created_at")]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public DateTime CreatedAt { get; set; }
}
