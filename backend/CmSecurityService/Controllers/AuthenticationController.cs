
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CmSecurityService.Controllers;

[ApiController]
[Route("api/security/v1/auth")]
public class AuthenticationController : ControllerBase
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<AuthenticationController> _logger;

    public AuthenticationController(
        IHttpClientFactory httpClientFactory,
        ILogger<AuthenticationController> logger)
    {
        _httpClientFactory = httpClientFactory;
        _logger = logger;
    }

    [HttpPost("login")]
    [AllowAnonymous]
    public async Task<IActionResult> Login(
        [FromBody] LoginRequest request)
    {
        var client = _httpClientFactory.CreateClient("Registration");

        try
        {
            // Step 1: Authenticate the credentials with Registration.
            var loginResponse = await client.PostAsJsonAsync(
                "api/login/authenticate",
                new
                {
                    username = request.Username,
                    password = request.Password,
                    rememberMe = request.RememberMe
                });

            if (!loginResponse.IsSuccessStatusCode)
            {
                return Unauthorized(new
                {
                    message = "Invalid username or password."
                });
            }

            var loginData =
                await loginResponse.Content.ReadFromJsonAsync<RegistrationLoginResponse>();

            if (string.IsNullOrWhiteSpace(loginData?.AccessToken))
            {
                _logger.LogWarning(
                    "Registration returned a successful login response without an access token.");

                return StatusCode(502, new
                {
                    message = "Registration returned an invalid login response."
                });
            }

            // Step 2: Ask Registration to validate the returned JWT.
            using var validationRequest = new HttpRequestMessage(
                HttpMethod.Post,
                "api/login/validate");

            validationRequest.Headers.Authorization =
                new System.Net.Http.Headers.AuthenticationHeaderValue(
                    "Bearer",
                    loginData.AccessToken);

            var validationResponse = await client.SendAsync(validationRequest);

            if (!validationResponse.IsSuccessStatusCode)
            {
                return Unauthorized(new
                {
                    message = "Registration could not validate the login."
                });
            }

            var validationData =
                await validationResponse.Content.ReadFromJsonAsync<RegistrationValidationResponse>();

            if (validationData?.Authenticated != true ||
                string.IsNullOrWhiteSpace(validationData.UserId))
            {
                return Unauthorized(new
                {
                    message = "Registration did not confirm the user's identity."
                });
            }

            // Step 3: Create a Security cookie identity.
            // Keep the Registration user ID in "sub" because the
            // Security authorization handlers use that claim.
            var claims = new List<Claim>
            {
                new Claim("sub", validationData.UserId),
                new Claim(ClaimTypes.NameIdentifier, validationData.UserId),
                new Claim(
                    ClaimTypes.Name,
                    validationData.Username ?? request.Username)
            };

            if (validationData.Roles != null)
            {
                foreach (var role in validationData.Roles)
                {
                    if (!string.IsNullOrWhiteSpace(role))
                    {
                        claims.Add(new Claim(ClaimTypes.Role, role));
                    }
                }
            }

            var identity = new ClaimsIdentity(
                claims,
                CookieAuthenticationDefaults.AuthenticationScheme);

            var principal = new ClaimsPrincipal(identity);

            var properties = new AuthenticationProperties
            {
                IsPersistent = request.RememberMe,
                AllowRefresh = true
            };

            await HttpContext.SignInAsync(
                CookieAuthenticationDefaults.AuthenticationScheme,
                principal,
                properties);

            return Ok(new
            {
                authenticated = true,
                username = validationData.Username ?? request.Username,
                roles = validationData.Roles ?? Array.Empty<string>()
            });
        }
        catch (HttpRequestException exception)
        {
            _logger.LogError(
                exception,
                "Could not communicate with the Registration service.");

            return StatusCode(503, new
            {
                message = "The Registration service is currently unavailable."
            });
        }
        catch (JsonException exception)
        {
            _logger.LogError(
                exception,
                "Registration returned an invalid response.");

            return StatusCode(502, new
            {
                message = "The Registration service returned an invalid response."
            });
        }
    }

    [HttpPost("logout")]
    [Authorize]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync(
            CookieAuthenticationDefaults.AuthenticationScheme);

        return Ok(new
        {
            message = "Logged out successfully."
        });
    }

    [HttpGet("me")]
    [Authorize]
    public IActionResult Me()
    {
        return Ok(new
        {
            authenticated = true,
            userId = User.FindFirst("sub")?.Value,
            username = User.Identity?.Name,
            roles = User.FindAll(ClaimTypes.Role)
                .Select(claim => claim.Value)
                .ToArray()
        });
    }
}

public class LoginRequest
{
    public string Username { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public bool RememberMe { get; set; }
}

public class RegistrationLoginResponse
{
    public string? AccessToken { get; set; }
}

public class RegistrationValidationResponse
{
    public bool Authenticated { get; set; }
    public string? UserId { get; set; }
    public string? Username { get; set; }
    public string[]? Roles { get; set; }
}
