using System.Text.Json;
using CmSecurityService.Calls;
using CmSecurityService.Data;
using CmSecurityService.Forwarding.Entities;
using Microsoft.EntityFrameworkCore;

namespace CmSecurityService.Forwarding;

/// <summary>
/// Builds stable Transport payloads for road closures associated with Security calls,
/// and keeps the Security call -> Transport road closure id mapping so that updates and
/// resolutions modify the original Transport record instead of creating a new one.
/// </summary>
public sealed class TransportForwardingService : ITransportForwardingService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly ICallQueryService _calls;
    private readonly ITransportServiceClient _transportClient;
    private readonly AppDbContext _db;
    private readonly ILogger<TransportForwardingService> _logger;

    public TransportForwardingService(
        ICallQueryService calls,
        ITransportServiceClient transportClient,
        AppDbContext db,
        ILogger<TransportForwardingService> logger)
    {
        _calls = calls;
        _transportClient = transportClient;
        _db = db;
        _logger = logger;
    }

    public Task<TransportRoadClosureResult?> CreateRoadClosureAsync(
        Guid callId,
        RoadClosureForwardingRequest request,
        CancellationToken cancellationToken = default) =>
        SendRoadClosureAsync(callId, request, "active", cancellationToken);

    public Task<TransportRoadClosureResult?> UpdateRoadClosureAsync(
        Guid callId,
        RoadClosureForwardingRequest request,
        CancellationToken cancellationToken = default) =>
        SendRoadClosureUpdateAsync(callId, request, "active", cancellationToken);

    public Task<TransportRoadClosureResult?> ResolveRoadClosureAsync(
        Guid callId,
        RoadClosureForwardingRequest request,
        CancellationToken cancellationToken = default) =>
        SendRoadClosureUpdateAsync(callId, request, "resolved", cancellationToken);

    private async Task<TransportRoadClosureResult?> SendRoadClosureAsync(
        Guid callId,
        RoadClosureForwardingRequest request,
        string status,
        CancellationToken cancellationToken)
    {
        var call = await _calls.GetCallByIdAsync(callId, cancellationToken);
        if (call is null)
        {
            return null;
        }

        // Keep this value identical for create, update, and resolve operations.
        var externalId = $"SECURITY-{call.Id:N}";

        // A second POST would make Transport create a duplicate record, so refuse it.
        var existing = await _db.TransportRoadClosureMappings
            .AsNoTracking()
            .FirstOrDefaultAsync(m => m.SecurityCallId == call.Id, cancellationToken);
        if (existing is not null)
        {
            return new TransportRoadClosureResult(
                false,
                StatusCodes.Status409Conflict,
                externalId,
                null,
                $"A Transport road closure (id {existing.TransportRoadClosureId}) already exists for this call. Use update or resolve instead.",
                existing.TransportRoadClosureId);
        }

        var payload = new TransportRoadClosurePayload
        {
            Address = request.Address,
            AffectedArea = request.AffectedArea,
            AffectedSegments = request.AffectedSegments,
            Description = request.Description,
            EndTime = request.EndTime,
            ExternalId = externalId,
            Latitude = request.Latitude,
            Longitude = request.Longitude,
            RadiusMeters = request.RadiusMeters,
            RouteIds = request.RouteIds,
            SourceService = "security",
            StartTime = request.StartTime,
            Status = status,
            StopIds = request.StopIds,
            Title = request.Title,
            TripIds = request.TripIds,
            Type = "road_closure",
            VehicleIds = request.VehicleIds
        };

        TransportRoadClosureResult result;
        try
        {
            result = await _transportClient.SendRoadClosureAsync(payload, cancellationToken);
        }
        catch (HttpRequestException exception)
        {
            _logger.LogError(exception, "Could not reach Transport while forwarding road closure for call {CallId}.", callId);
            return GatewayFailure(StatusCodes.Status502BadGateway, externalId,
                "Could not complete the outbound request. Check Registration authentication and Transport connectivity.");
        }
        catch (TaskCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogError(exception, "Transport request timed out for call {CallId}.", callId);
            return GatewayFailure(StatusCodes.Status504GatewayTimeout, externalId,
                "The Transport service request timed out.");
        }

        if (!result.Success)
        {
            return result;
        }

        // Transport has now created the record: extract and persist its id for later PATCH calls.
        if (!TryReadTransportId(result.ResponseBody, out var transportId))
        {
            _logger.LogError(
                "Transport created a road closure for call {CallId} but the response had no valid positive integer id. Body: {Body}",
                callId, result.ResponseBody);
            return result with
            {
                Success = false,
                HttpStatusCode = StatusCodes.Status502BadGateway,
                ErrorMessage = "Transport accepted the road closure but did not return a valid id, so it could not be tracked for later updates."
            };
        }

        try
        {
            var now = DateTime.UtcNow;
            _db.TransportRoadClosureMappings.Add(new TransportRoadClosureMapping
            {
                SecurityCallId = call.Id,
                TransportRoadClosureId = transportId,
                CreatedAt = now,
                UpdatedAt = now
            });
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception)
        {
            _logger.LogError(
                exception,
                "Transport road closure {TransportId} was created for call {CallId} but the mapping could not be saved.",
                transportId, callId);
            return result with
            {
                Success = false,
                HttpStatusCode = StatusCodes.Status500InternalServerError,
                ErrorMessage = $"Transport created road closure {transportId} but Security could not save the mapping.",
                TransportRoadClosureId = transportId
            };
        }

        return result with { TransportRoadClosureId = transportId };
    }

    private async Task<TransportRoadClosureResult?> SendRoadClosureUpdateAsync(
        Guid callId,
        RoadClosureForwardingRequest request,
        string status,
        CancellationToken cancellationToken)
    {
        var call = await _calls.GetCallByIdAsync(callId, cancellationToken);
        if (call is null)
        {
            return null;
        }

        // Keep the same internal reference used when the closure was created.
        var externalId = $"SECURITY-{call.Id:N}";

        var mapping = await _db.TransportRoadClosureMappings
            .FirstOrDefaultAsync(m => m.SecurityCallId == call.Id, cancellationToken);
        if (mapping is null || mapping.TransportRoadClosureId <= 0)
        {
            return new TransportRoadClosureResult(
                false,
                StatusCodes.Status409Conflict,
                externalId,
                null,
                "No Transport road closure has been recorded for this call. Create the road closure first.");
        }

        var payload = new TransportRoadClosureUpdatePayload
        {
            Address = request.Address,
            AffectedArea = request.AffectedArea,
            AffectedSegments = request.AffectedSegments ?? new List<string>(),
            Description = request.Description,
            EndTime = request.EndTime,
            RouteIds = request.RouteIds ?? new List<int>(),
            StartTime = request.StartTime,
            Status = status,
            StopIds = request.StopIds ?? new List<int>(),
            Title = request.Title,
            TripIds = request.TripIds ?? new List<int>(),
            VehicleIds = request.VehicleIds ?? new List<int>()
        };

        TransportRoadClosureResult result;
        try
        {
            result = await _transportClient.SendRoadClosureUpdateAsync(
                mapping.TransportRoadClosureId,
                payload,
                externalId,
                cancellationToken);
        }
        catch (HttpRequestException exception)
        {
            _logger.LogError(exception, "Could not reach Transport while updating road closure for call {CallId}.", callId);
            return GatewayFailure(StatusCodes.Status502BadGateway, externalId,
                "Could not complete the outbound request. Check Registration authentication and Transport connectivity.",
                mapping.TransportRoadClosureId);
        }
        catch (TaskCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogError(exception, "Transport request timed out for call {CallId}.", callId);
            return GatewayFailure(StatusCodes.Status504GatewayTimeout, externalId,
                "The Transport service request timed out.",
                mapping.TransportRoadClosureId);
        }

        if (result.Success)
        {
            try
            {
                mapping.UpdatedAt = DateTime.UtcNow;
                await _db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException exception)
            {
                // The Transport update already succeeded; the timestamp is informational only.
                _logger.LogWarning(exception, "Could not touch mapping timestamp for call {CallId}.", callId);
            }
        }

        return result with { TransportRoadClosureId = mapping.TransportRoadClosureId };
    }

    private static TransportRoadClosureResult GatewayFailure(
        int statusCode,
        string externalId,
        string message,
        int? transportId = null) =>
        new(false, statusCode, externalId, null, message, transportId);

    /// <summary>
    /// Reads the top-level "id" from the Transport response and accepts only positive integers.
    /// </summary>
    private static bool TryReadTransportId(string? responseBody, out int id)
    {
        id = 0;
        if (string.IsNullOrWhiteSpace(responseBody))
        {
            return false;
        }

        try
        {
            var parsed = JsonSerializer.Deserialize<TransportRoadClosureResponse>(responseBody, JsonOptions);
            if (parsed is { Id: > 0 })
            {
                id = parsed.Id;
                return true;
            }
        }
        catch (JsonException)
        {
            // Fall through: not a usable response.
        }

        return false;
    }
}
