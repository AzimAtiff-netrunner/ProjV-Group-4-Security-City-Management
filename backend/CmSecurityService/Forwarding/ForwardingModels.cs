using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace CmSecurityService.Forwarding;

public record EmergencyLocationPayload(
    [property: JsonPropertyName("latitude")] double Latitude,
    [property: JsonPropertyName("longitude")] double Longitude,
    [property: JsonPropertyName("address")] string Address
);

public record EmergencyIncidentPayload(
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("severity")] string Severity,
    [property: JsonPropertyName("location")] EmergencyLocationPayload Location,
    [property: JsonPropertyName("description")] string Description,
    [property: JsonPropertyName("callerName")] string? CallerName,
    [property: JsonPropertyName("callerPhone")] string? CallerPhone,
    [property: JsonPropertyName("sourceCallId")] Guid SourceCallId
);

public record EmergencyServiceResponse(
    [property: JsonPropertyName("id")] string? Id,
    [property: JsonPropertyName("emergencyIncidentId")] string? EmergencyIncidentId,
    [property: JsonPropertyName("status")] string? Status
)
{
    public string? ResolvedIncidentId => !string.IsNullOrWhiteSpace(Id) ? Id : EmergencyIncidentId;
}

public record ForwardCallRequest(
    [Required] Guid CallId,
    [Required] string TargetService,
    string? IncidentType = null,
    string? Severity = null,
    string? Address = null,
    double? Latitude = null,
    double? Longitude = null,
    string? CallerName = null,
    string? CallerPhone = null,
    string? DispatcherNotes = null
);

public record UpdateCallStatusRequest(
    [Required] string Status,
    string? ExternalReferenceId = null,
    string? Notes = null
);

public record ForwardingRecord(
    Guid ForwardingId,
    Guid CallId,
    string TargetService,
    string Status,
    string? ExternalReferenceId,
    string? ErrorMessage,
    DateTime AttemptedAtUtc,
    int AttemptCount
);
