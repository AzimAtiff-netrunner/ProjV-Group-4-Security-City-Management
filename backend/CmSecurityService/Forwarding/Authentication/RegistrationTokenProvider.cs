using System.IdentityModel.Tokens.Jwt;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Microsoft.IdentityModel.Tokens;

namespace CmSecurityService.Forwarding.Authentication;

/// <summary>
/// Authenticates the Security service account with Registration and caches its JWT.
/// </summary>
public sealed class RegistrationTokenProvider : IRegistrationTokenProvider
{
    private static readonly TimeSpan RefreshBuffer = TimeSpan.FromMinutes(1);

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IConfiguration _configuration;
    private readonly ILogger<RegistrationTokenProvider> _logger;
    private readonly SemaphoreSlim _refreshLock = new(1, 1);

    private string? _accessToken;
    private DateTimeOffset _expiresAtUtc;

    public RegistrationTokenProvider(
        IHttpClientFactory httpClientFactory,
        IConfiguration configuration,
        ILogger<RegistrationTokenProvider> logger)
    {
        _httpClientFactory = httpClientFactory;
        _configuration = configuration;
        _logger = logger;
    }

    public async Task<string> GetAccessTokenAsync(CancellationToken cancellationToken = default)
    {
        if (HasUsableToken())
        {
            return _accessToken!;
        }

        await _refreshLock.WaitAsync(cancellationToken);
        try
        {
            // another request may have refreshed the token while this request waited
            if (HasUsableToken())
            {
                return _accessToken!;
            }

            return await AuthenticateAsync(cancellationToken);
        }
        finally
        {
            _refreshLock.Release();
        }
    }

    public void InvalidateAccessToken()
    {
        _accessToken = null;
        _expiresAtUtc = DateTimeOffset.MinValue;
    }

    private bool HasUsableToken() =>
        !string.IsNullOrWhiteSpace(_accessToken) &&
        DateTimeOffset.UtcNow < _expiresAtUtc - RefreshBuffer;

    private async Task<string> AuthenticateAsync(CancellationToken cancellationToken)
    {
        var username = _configuration["Registration:ServiceAccount:Username"];
        var password = _configuration["Registration:ServiceAccount:Password"];

        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
        {
            throw new InvalidOperationException(
                "Registration service account credentials are missing. Configure " +
                "Registration:ServiceAccount:Username and Registration:ServiceAccount:Password.");
        }

        var client = _httpClientFactory.CreateClient("Registration");
        using var response = await client.PostAsJsonAsync(
            "api/login/authenticate",
            new RegistrationServiceLoginRequest(username, password, false),
            cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            _logger.LogError(
                "Registration service-account authentication failed with HTTP {StatusCode}.",
                (int)response.StatusCode);
            throw new HttpRequestException(
                $"Registration authentication failed with HTTP {(int)response.StatusCode}.");
        }

        var loginResponse = await response.Content.ReadFromJsonAsync<RegistrationServiceLoginResponse>(
            cancellationToken: cancellationToken);

        if (string.IsNullOrWhiteSpace(loginResponse?.AccessToken))
        {
            throw new InvalidOperationException(
                "Registration returned a successful response without an accessToken.");
        }

        DateTimeOffset expiresAtUtc;
        try
        {
            // read the JWT exp claim so the token is refreshed before it expires
            var jwt = new JwtSecurityTokenHandler().ReadJwtToken(loginResponse.AccessToken);
            expiresAtUtc = new DateTimeOffset(jwt.ValidTo, TimeSpan.Zero);
        }
        catch (Exception exception) when (exception is ArgumentException or FormatException or SecurityTokenException)
        {
            throw new InvalidOperationException(
                "Registration returned an accessToken that is not a readable JWT.",
                exception);
        }

        if (expiresAtUtc <= DateTimeOffset.UtcNow)
        {
            throw new InvalidOperationException("Registration returned an expired accessToken.");
        }

        _accessToken = loginResponse.AccessToken;
        _expiresAtUtc = expiresAtUtc;

        _logger.LogInformation(
            "Obtained a Registration service token expiring at {TokenExpiryUtc}.",
            expiresAtUtc);

        return _accessToken;
    }

    private sealed record RegistrationServiceLoginRequest(
        [property: JsonPropertyName("username")] string Username,
        [property: JsonPropertyName("password")] string Password,
        [property: JsonPropertyName("rememberMe")] bool RememberMe);

    private sealed class RegistrationServiceLoginResponse
    {
        [JsonPropertyName("accessToken")]
        public string? AccessToken { get; set; }
    }
}
