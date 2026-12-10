using CmSecurityService.Data;
using CmSecurityService.Forwarding;
using CmSecurityService.Forwarding.Authentication;
using CmSecurityService.Calls;
using CmSecurityService.Common;
using CmSecurityService.Incidents;
using CmSecurityService.Vehicles;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.IdentityModel.Tokens;
using System.Text;
using CmSecurityService.Models;
using Microsoft.Extensions.Options;
using System.Security.Principal;
using CmSecurityService.Authorization;
using Microsoft.OpenApi.Models;
using CmSecurityService.Applications;
using CmSecurityService.RoadClosures;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddControllers();

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
if (string.IsNullOrWhiteSpace(connectionString))
{
    throw new InvalidOperationException("database connection string is missing");
}

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseMySql(connectionString, new MySqlServerVersion(new Version(8, 0, 36))));

// Register View Incidents Service (#216)
builder.Services.AddIncidentViewing();

builder.Services.AddSingleton<IRoadClosureService, InMemoryRoadClosureService>();

// Register 9-1-1 Call Forwarding Client & Service (#219)
builder.Services.AddHttpClient<IEmergencyServiceClient, EmergencyServiceClient>(client =>
{
    var emergencyUrl = builder.Configuration["Services:EmergencyServiceUrl"] ?? "http://localhost:5000";
    client.BaseAddress = new Uri(emergencyUrl);
    client.Timeout = TimeSpan.FromSeconds(10);
    client.DefaultRequestHeaders.Add("Accept", "application/json");
});
builder.Services.AddSingleton<IForwardingService, InMemoryForwardingService>();
// Shared error format for all endpoints (Security Service API Details, section 1)
builder.Services.AddSharedErrorFormat();

// Register Birendra's View 9-1-1 Calls Service (Sprint 2)
builder.Services.AddCallViewing();

// Register vehicle list and telemetry service (Police Vehicle Telemetry)
builder.Services.AddVehicleTelemetry();
// Register Review Police Applications Service (#222)
builder.Services.AddPoliceApplications();

// OpenAPI/Swagger configuration
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "Security Service API", 
        Version = "v1"
    });

    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "Enter you JWT token"
    });

    options.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference
                {
                    Type = ReferenceType.SecurityScheme,
                    Id = "Bearer"
                }
            },
            Array.Empty<string>()
        }
    });
});


var jwtSecret = builder.Configuration["Jwt:Secret"]
    ?? throw new InvalidOperationException("Jwt:Secret is missing");

var jwtIssuer = builder.Configuration["Jwt:Issuer"]
    ?? throw new InvalidOperationException("Jwt:Issuer is missing");

var jwtAudience = builder.Configuration["Jwt:Audience"]
    ?? throw new InvalidOperationException("Jwt:Audience is missing");

builder.Services
    .AddAuthentication(options =>
    {
        options.DefaultScheme = "Smart";
        options.DefaultAuthenticateScheme = "Smart";
        options.DefaultChallengeScheme = "Smart";
    })
    .AddPolicyScheme("Smart", "Bearer or Cookie", options =>
    {
        options.ForwardDefaultSelector = context =>
            context.Request.Headers.ContainsKey("Authorization")
                ? JwtBearerDefaults.AuthenticationScheme
                : CookieAuthenticationDefaults.AuthenticationScheme;
    })
    .AddCookie(CookieAuthenticationDefaults.AuthenticationScheme, options =>
    {
        options.Cookie.Name = "Security.Auth";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Lax;

        options.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
            ? CookieSecurePolicy.SameAsRequest
            : CookieSecurePolicy.Always;

        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.SlidingExpiration = true;

        // API requests should receive status codes, not browser redirects.
        options.Events.OnRedirectToLogin = context =>
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return Task.CompletedTask;
        };

        options.Events.OnRedirectToAccessDenied = context =>
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        };
    })
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false;

        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwtIssuer,
            ValidateAudience = true,
            ValidAudience = jwtAudience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(
                Encoding.UTF8.GetBytes(jwtSecret)),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30)
        };
    });


builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("SecurityAdministrator", policy =>
    {
        policy.RequireAuthenticatedUser();
        policy.AddRequirements(new AdministratorRequirement());
    });

    // Vehicle telemetry: any active officer may read, only Security Administrators may record.
    options.AddPolicy(TelemetryPolicies.Viewer, policy =>
    {
        policy.RequireAuthenticatedUser();
        policy.AddRequirements(new OfficerRoleRequirement(TelemetryPolicies.ViewerRoles));
    });

    options.AddPolicy(TelemetryPolicies.Writer, policy =>
    {
        policy.RequireAuthenticatedUser();
        policy.AddRequirements(new OfficerRoleRequirement(TelemetryPolicies.WriterRoles));
    });

    options.AddPolicy(TelemetryPolicies.Manager, policy =>
    {
        policy.RequireAuthenticatedUser();
        policy.AddRequirements(new OfficerRoleRequirement(TelemetryPolicies.ManagerRoles));
    });
});

builder.Services.AddScoped<IAuthorizationHandler, SecurityAdministratorHandler>();
builder.Services.AddScoped<IAuthorizationHandler, OfficerRoleHandler>();

var frontendOrigin = builder.Configuration["Frontend:Origin"]
    ?? "http://localhost:5173";

builder.Services.AddCors(options =>
{
    options.AddPolicy("Frontend", policy =>
    {
        policy.WithOrigins(frontendOrigin)
              .AllowAnyHeader()
              .AllowAnyMethod()
              .AllowCredentials();
    });
});
var registrationUrl = builder.Configuration["Registration:BaseUrl"]
    ?? throw new InvalidOperationException("Registration:BaseUrl is missing");

builder.Services.AddHttpClient("Registration", client =>
{
    client.BaseAddress = new Uri(registrationUrl);
    client.Timeout = TimeSpan.FromSeconds(15);
    client.DefaultRequestHeaders.Add("Accept", "application/json");
});

// Registration service account token is shared by outbound service integrations.
builder.Services.AddSingleton<IRegistrationTokenProvider, RegistrationTokenProvider>();

// Transport integration: only road-closure create, update, and resolve operations.
var transportUrl = builder.Configuration["Services:TransportServiceUrl"]
    ?? "https://rg-public-transport.azurewebsites.net/";

builder.Services.AddHttpClient<ITransportServiceClient, TransportServiceClient>(client =>
{
    client.BaseAddress = new Uri(transportUrl);
    client.Timeout = TimeSpan.FromSeconds(15);
    client.DefaultRequestHeaders.Add("Accept", "application/json");
});
builder.Services.AddScoped<ITransportForwardingService, TransportForwardingService>();

var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();
app.UseCors("Frontend");

app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/health", () =>
{
    return Results.Ok(new
    {
        status = "Healthy"
    });
});

app.MapControllers();

app.Run();

public partial class Program { }








