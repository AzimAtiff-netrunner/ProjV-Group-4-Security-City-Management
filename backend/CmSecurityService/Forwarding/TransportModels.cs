using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using CmSecurityService.Vehicles;

namespace CmSecurityService.Forwarding;

/// <summary>
/// Information supplied by a dispatcher when creating or updating a road closure.
/// The Security service supplies the create identifier and operation status.
/// </summary>
public sealed class RoadClosureForwardingRequest : IValidatableObject
{
    [Required]
    public Address Address { get; set; } = new();

    [Required]
    [StringLength(200)]
    public string Title { get; set; } = string.Empty;

    [Required]
    [StringLength(2000)]
    public string Description { get; set; } = string.Empty;

    [StringLength(500)]
    public string? AffectedArea { get; set; }

    public List<string>? AffectedSegments { get; set; }

    public DateTimeOffset? StartTime { get; set; }

    public DateTimeOffset? EndTime { get; set; }

    [Range(-90, 90)]
    public double? Latitude { get; set; }

    [Range(-180, 180)]
    public double? Longitude { get; set; }

    [Range(1, 100000)]
    public int? RadiusMeters { get; set; }

    public List<int>? RouteIds { get; set; }

    public List<int>? StopIds { get; set; }

    public List<int>? TripIds { get; set; }

    public List<int>? VehicleIds { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Latitude.HasValue != Longitude.HasValue)
        {
            yield return new ValidationResult(
                "Latitude and longitude must either both be supplied or both be omitted.",
                new[] { nameof(Latitude), nameof(Longitude) });
        }

        if (StartTime.HasValue && EndTime.HasValue && EndTime <= StartTime)
        {
            yield return new ValidationResult(
                "EndTime must be later than StartTime.",
                new[] { nameof(StartTime), nameof(EndTime) });
        }
    }
}

/// <summary>
/// Exact JSON contract sent to the Transport Service.
/// </summary>
public sealed class TransportRoadClosurePayload
{
    [JsonPropertyName("address")]
    public Address Address { get; init; } = new();

    [JsonPropertyName("affected_area")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? AffectedArea { get; init; }

    [JsonPropertyName("affected_segments")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<string>? AffectedSegments { get; init; }

    [JsonPropertyName("description")]
    public string Description { get; init; } = string.Empty;

    [JsonPropertyName("end_time")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTimeOffset? EndTime { get; init; }

    [JsonPropertyName("external_id")]
    public string ExternalId { get; init; } = string.Empty;

    [JsonPropertyName("latitude")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? Latitude { get; init; }

    [JsonPropertyName("longitude")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? Longitude { get; init; }

    [JsonPropertyName("radius_meters")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? RadiusMeters { get; init; }

    [JsonPropertyName("route_ids")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<int>? RouteIds { get; init; }

    [JsonPropertyName("source_service")]
    public string SourceService { get; init; } = "security";

    [JsonPropertyName("start_time")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTimeOffset? StartTime { get; init; }

    [JsonPropertyName("status")]
    public string Status { get; init; } = "active";

    [JsonPropertyName("stop_ids")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<int>? StopIds { get; init; }

    [JsonPropertyName("title")]
    public string Title { get; init; } = string.Empty;

    [JsonPropertyName("trip_ids")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<int>? TripIds { get; init; }

    [JsonPropertyName("type")]
    public string Type { get; init; } = "road_closure";

    [JsonPropertyName("vehicle_ids")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<int>? VehicleIds { get; init; }
}


/// <summary>
/// Exact JSON contract used by the Transport API for updating or resolving a closure.
/// This intentionally excludes create-only identifiers and fields not present in the
/// confirmed update/resolve request schema.
/// </summary>
public sealed class TransportRoadClosureUpdatePayload
{
    [JsonPropertyName("address")]
    public Address Address { get; init; } = new();

    [JsonPropertyName("affected_area")]
    public string? AffectedArea { get; init; }

    [JsonPropertyName("affected_segments")]
    public List<string> AffectedSegments { get; init; } = new();

    [JsonPropertyName("description")]
    public string Description { get; init; } = string.Empty;

    [JsonPropertyName("end_time")]
    public DateTimeOffset? EndTime { get; init; }

    [JsonPropertyName("route_ids")]
    public List<int> RouteIds { get; init; } = new();

    [JsonPropertyName("start_time")]
    public DateTimeOffset? StartTime { get; init; }

    [JsonPropertyName("status")]
    public string Status { get; init; } = "active";

    [JsonPropertyName("stop_ids")]
    public List<int> StopIds { get; init; } = new();

    [JsonPropertyName("title")]
    public string Title { get; init; } = string.Empty;

    [JsonPropertyName("trip_ids")]
    public List<int> TripIds { get; init; } = new();

    [JsonPropertyName("vehicle_ids")]
    public List<int> VehicleIds { get; init; } = new();
}

/// <summary>
/// Result of sending a road-closure request to Transport.
/// </summary>
public sealed record TransportRoadClosureResult(
    bool Success,
    int HttpStatusCode,
    string ExternalId,
    string? ResponseBody,
    string? ErrorMessage = null,
    int? TransportRoadClosureId = null);

/// <summary>
/// Subset of the Transport create response that Security needs to persist.
/// </summary>
public sealed class TransportRoadClosureResponse
{
    [JsonPropertyName("id")]
    public int Id { get; set; }
}
