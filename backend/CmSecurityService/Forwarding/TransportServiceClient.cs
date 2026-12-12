using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using CmSecurityService.Forwarding.Authentication;
using System.Text.Json;

namespace CmSecurityService.Forwarding;

/// <summary>
/// HTTP client for the Transport road-closures endpoints (POST to create, PATCH by id to update/resolve).
/// </summary>
public sealed class TransportServiceClient : ITransportServiceClient
{
    private const string RoadClosuresPath = "api/transport/v1/road-closures";

    private readonly HttpClient _httpClient;
    private readonly IRegistrationTokenProvider _tokenProvider;
    private readonly ILogger<TransportServiceClient> _logger;

    public TransportServiceClient(
        HttpClient httpClient,
        IRegistrationTokenProvider tokenProvider,
        ILogger<TransportServiceClient> logger)
    {
        _httpClient = httpClient;
        _tokenProvider = tokenProvider;
        _logger = logger;
    }

    /// <summary>Create: POST /api/transport/v1/road-closures.</summary>
    public Task<TransportRoadClosureResult> SendRoadClosureAsync(
        TransportRoadClosurePayload payload,
        CancellationToken cancellationToken = default) =>
        SendAndHandleResponseAsync(
            HttpMethod.Post,
            RoadClosuresPath,
            payload,
            payload.ExternalId,
            cancellationToken);

    /// <summary>Update or resolve: PATCH /api/transport/v1/road-closures/{id}.</summary>
    public Task<TransportRoadClosureResult> SendRoadClosureUpdateAsync(
        int transportRoadClosureId,
        TransportRoadClosureUpdatePayload payload,
        string externalId,
        CancellationToken cancellationToken = default)
    {
        if (transportRoadClosureId <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(transportRoadClosureId),
                transportRoadClosureId,
                "The Transport road closure id must be a positive integer.");
        }

        return SendAndHandleResponseAsync(
            HttpMethod.Patch,
            $"{RoadClosuresPath}/{transportRoadClosureId}",
            payload,
            externalId,
            cancellationToken);
    }

    private async Task<TransportRoadClosureResult> SendAndHandleResponseAsync<TPayload>(
        HttpMethod method,
        string path,
        TPayload payload,
        string externalId,
        CancellationToken cancellationToken)
    {
        var response = await SendWithTokenAsync(method, path, payload, cancellationToken);

        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            response.Dispose();
            _tokenProvider.InvalidateAccessToken();
            _logger.LogWarning("Transport rejected the cached token. Refreshing it and retrying once.");
            response = await SendWithTokenAsync(method, path, payload, cancellationToken);
        }

        using (response)
        {
            var responseBody = await response.Content.ReadAsStringAsync(cancellationToken);
            var success = response.IsSuccessStatusCode;

            if (!success)
            {
                _logger.LogWarning(
                    "Transport road-closure request failed with HTTP {StatusCode}.",
                    (int)response.StatusCode);
            }

            return new TransportRoadClosureResult(
                success,
                (int)response.StatusCode,
                externalId,
                responseBody,
                success ? null : $"Transport returned HTTP {(int)response.StatusCode}.");
        }
    }

    private async Task<HttpResponseMessage> SendWithTokenAsync<TPayload>(
        HttpMethod method,
        string path,
        TPayload payload,
        CancellationToken cancellationToken)
    {
        var accessToken = await _tokenProvider.GetAccessTokenAsync(cancellationToken);
        using var request = new HttpRequestMessage(method, path)
        {
            Content = JsonContent.Create(payload, options: new JsonSerializerOptions(JsonSerializerDefaults.Web))
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        return await _httpClient.SendAsync(request, cancellationToken);
    }
}
