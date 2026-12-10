using System.Collections.Concurrent;

namespace CmSecurityService.Forwarding;

public class InMemoryForwardingService : IForwardingService
{
    private readonly IEmergencyServiceClient _emergencyClient;
    private readonly ILogger<InMemoryForwardingService> _logger;
    private readonly ConcurrentDictionary<Guid, ForwardingRecord> _recordsByCallId = new();

    private static readonly string[] FireKeywords = ["fire", "smoke", "explosion", "gas leak", "arson", "blaze"];
    private static readonly string[] EmsKeywords = ["medical", "ems", "ambulance", "injury", "unconscious", "overdose", "cardiac", "bleeding"];

    public InMemoryForwardingService(
        IEmergencyServiceClient emergencyClient,
        ILogger<InMemoryForwardingService> logger)
    {
        _emergencyClient = emergencyClient;
        _logger = logger;
    }

    public bool RequiresEmergencyForwarding(string incidentType, string description, out string recommendedService)
    {
        var combined = $"{incidentType} {description}".ToLowerInvariant();

        if (FireKeywords.Any(k => combined.Contains(k)))
        {
            recommendedService = "Fire";
            return true;
        }

        if (EmsKeywords.Any(k => combined.Contains(k)))
        {
            recommendedService = "EMS";
            return true;
        }

        recommendedService = string.Empty;
        return false;
    }

    public async Task<ForwardingRecord> ForwardCallAsync(
        ForwardCallRequest request,
        CancellationToken cancellationToken = default)
    {
        if (_recordsByCallId.TryGetValue(request.CallId, out var existing) && existing.Status == "Forwarded")
        {
            _logger.LogInformation(
                "Call {CallId} was already forwarded (Ref: {RefId}). Returning existing record.",
                request.CallId,
                existing.ExternalReferenceId);
            return existing;
        }

        var attemptNumber = (existing?.AttemptCount ?? 0) + 1;

        var mappedType = request.IncidentType switch
        {
            "Fire" or "Medical" or "Rescue" or "Hazmat" or "Weather" or "Other" => request.IncidentType,
            _ => request.TargetService.Equals("EMS", StringComparison.OrdinalIgnoreCase) ? "Medical" : "Fire"
        };

        var mappedSeverity = request.Severity switch
        {
            "Critical" or "High" or "Medium" or "Low" => request.Severity,
            _ => "High"
        };

        var payload = new EmergencyIncidentPayload(
            Type: mappedType,
            Severity: mappedSeverity,
            Location: new EmergencyLocationPayload(
                Latitude: request.Latitude ?? 43.4643,
                Longitude: request.Longitude ?? -80.5204,
                Address: string.IsNullOrWhiteSpace(request.Address) ? "Waterloo, ON" : request.Address
            ),
            Description: string.IsNullOrWhiteSpace(request.DispatcherNotes)
                ? $"Forwarded 9-1-1 call {request.CallId} requiring {request.TargetService} response."
                : request.DispatcherNotes,
            CallerName: request.CallerName ?? "Unknown Caller",
            CallerPhone: request.CallerPhone ?? "000-000-0000",
            SourceCallId: request.CallId
        );

        var response = await _emergencyClient.ForwardIncidentAsync(payload, cancellationToken);
        var incidentId = response?.ResolvedIncidentId;

        ForwardingRecord updatedRecord;
        if (!string.IsNullOrWhiteSpace(incidentId))
        {
            updatedRecord = new ForwardingRecord(
                ForwardingId: existing?.ForwardingId ?? Guid.NewGuid(),
                CallId: request.CallId,
                TargetService: request.TargetService,
                Status: "Forwarded",
                ExternalReferenceId: incidentId,
                ErrorMessage: null,
                AttemptedAtUtc: DateTime.UtcNow,
                AttemptCount: attemptNumber
            );
        }
        else
        {
            updatedRecord = new ForwardingRecord(
                ForwardingId: existing?.ForwardingId ?? Guid.NewGuid(),
                CallId: request.CallId,
                TargetService: request.TargetService,
                Status: "Failed",
                ExternalReferenceId: null,
                ErrorMessage: "Emergency service rejected the request or was unreachable.",
                AttemptedAtUtc: DateTime.UtcNow,
                AttemptCount: attemptNumber
            );
        }

        _recordsByCallId[request.CallId] = updatedRecord;
        return updatedRecord;
    }

    public IReadOnlyList<ForwardingRecord> GetForwardingHistory(Guid? callId = null)
    {
        var query = _recordsByCallId.Values.AsEnumerable();
        if (callId.HasValue)
        {
            query = query.Where(r => r.CallId == callId.Value);
        }
        return query.OrderByDescending(r => r.AttemptedAtUtc).ToList();
    }

    public ForwardingRecord? UpdateCallStatus(Guid callId, UpdateCallStatusRequest request)
    {
        if (!_recordsByCallId.TryGetValue(callId, out var existing))
        {
            return null;
        }

        var updated = existing with
        {
            Status = request.Status,
            ExternalReferenceId = request.ExternalReferenceId ?? existing.ExternalReferenceId
        };

        _recordsByCallId[callId] = updated;
        return updated;
    }
}
