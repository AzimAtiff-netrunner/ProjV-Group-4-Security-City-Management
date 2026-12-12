using System.IdentityModel.Tokens.Jwt;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using Microsoft.IdentityModel.Tokens;

namespace CmSecurityService.Forwarding;

public class EmergencyServiceClient : IEmergencyServiceClient
{
    private readonly HttpClient _httpClient;
    private readonly IConfiguration _configuration;
    private readonly ILogger<EmergencyServiceClient> _logger;

    public EmergencyServiceClient(
        HttpClient httpClient,
        IConfiguration configuration,
        ILogger<EmergencyServiceClient> logger)
    {
        _httpClient = httpClient;
        _configuration = configuration;
        _logger = logger;
    }

    public async Task<EmergencyServiceResponse?> ForwardIncidentAsync(
        EmergencyIncidentPayload payload,
        CancellationToken cancellationToken = default)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/emergency/v1/incidents")
            {
                Content = JsonContent.Create(payload)
            };

            var token = CreateServiceToken();
            if (!string.IsNullOrWhiteSpace(token))
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            }

            var response = await _httpClient.SendAsync(request, cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                var errorBody = await response.Content.ReadAsStringAsync(cancellationToken);
                _logger.LogError(
                    "Emergency Service call failed with HTTP {StatusCode}: {ErrorBody}",
                    (int)response.StatusCode,
                    errorBody);
                return null;
            }

            return await response.Content.ReadFromJsonAsync<EmergencyServiceResponse>(
                cancellationToken: cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error communicating with Emergency Service.");
            return null;
        }
    }

    private string? CreateServiceToken()
    {
        var secret = _configuration["Jwt:Secret"] ?? _configuration["Jwt:Key"];
        if (string.IsNullOrWhiteSpace(secret))
        {
            return null;
        }

        var issuer = _configuration["Jwt:Issuer"] ?? "CmSecurityService";
        var audience = _configuration["Jwt:Audience"] ?? "CmEmergencyClients";
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var token = new JwtSecurityToken(
            issuer: issuer,
            audience: audience,
            claims: [new Claim("service", "security")],
            expires: DateTime.UtcNow.AddMinutes(15),
            signingCredentials: creds);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}

