namespace CmSecurityService.Forwarding;

/// <summary>
/// Sends road-closure create (POST) and update/resolve (PATCH by id) requests to Transport.
/// </summary>
public interface ITransportServiceClient
{
    Task<TransportRoadClosureResult> SendRoadClosureAsync(
        TransportRoadClosurePayload payload,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// PATCHes an existing Transport road closure. <paramref name="transportRoadClosureId"/>
    /// is the positive integer id Transport returned when the closure was created.
    /// </summary>
    Task<TransportRoadClosureResult> SendRoadClosureUpdateAsync(
        int transportRoadClosureId,
        TransportRoadClosureUpdatePayload payload,
        string externalId,
        CancellationToken cancellationToken = default);
}
