namespace CmSecurityService.Forwarding.Authentication;

/// <summary>
/// Gets and refreshes the service account access token issued by Registration.
/// </summary>
public interface IRegistrationTokenProvider
{
    /// <summary>
    /// Returns a cached Registration token or authenticates again when it is near expiry.
    /// </summary>
    Task<string> GetAccessTokenAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Invalidates the cached token after a downstream service rejects it.
    /// </summary>
    void InvalidateAccessToken();
}
