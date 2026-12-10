namespace CmSecurityService.Forwarding;

/// <summary>
/// Coordinates Security call validation and Transport road-closure forwarding.
/// </summary>
public interface ITransportForwardingService
{
    Task<TransportRoadClosureResult?> CreateRoadClosureAsync(
        Guid callId,
        RoadClosureForwardingRequest request,
        CancellationToken cancellationToken = default);

    Task<TransportRoadClosureResult?> UpdateRoadClosureAsync(
        Guid callId,
        RoadClosureForwardingRequest request,
        CancellationToken cancellationToken = default);

    Task<TransportRoadClosureResult?> ResolveRoadClosureAsync(
        Guid callId,
        RoadClosureForwardingRequest request,
        CancellationToken cancellationToken = default);
}
