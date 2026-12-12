
using System.ComponentModel.DataAnnotations;

namespace CmSecurityService.Forwarding.Entities;

/// <summary>
/// Links a Security call to its road closure in the Transport service.
/// </summary>
public class TransportRoadClosureMapping
{
    public int Id { get; set; }

    public Guid SecurityCallId { get; set; }

    public int TransportRoadClosureId { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }
}
