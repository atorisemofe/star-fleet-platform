using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using StarFleet.Api.Auth;
using StarFleet.Api.Data;
using StarFleet.Api.Features.Locations;
using StarFleet.Api.Features.Organizations;
using StarFleet.Api.Features.Platform;
using StarFleet.Api.Features.Devices;
using StarFleet.Api.Integrations.Star;

var builder = WebApplication.CreateBuilder(args);
var connectionString = builder.Configuration.GetConnectionString("StarFleet")
    ?? (builder.Environment.IsDevelopment()
        ? "Host=localhost;Port=5432;Database=starfleet;Username=starfleet_app;Password=dev-only-change-me"
        : throw new InvalidOperationException("ConnectionStrings:StarFleet is required."));

builder.Services.AddDbContextFactory<StarFleetDbContext>(options => options.UseNpgsql(connectionString));
builder.Services.AddProblemDetails();
builder.Services.AddOpenApi();
builder.Services.AddScoped<OrganizationAccessService>();
builder.Services.AddScoped<AuditWriter>();
builder.Services.AddSingleton<PlatformAdminAccess>();
builder.Services.AddSingleton<StarSmcsOAuthService>();
builder.Services.AddHttpClient("StarOAuth");
builder.Services.AddHttpClient<IStarPrinterManagerClient, StarPrinterManagerClient>();
builder.Services.AddHttpClient<IStarEasyDeploymentClient, StarEasyDeploymentClient>();
builder.Services.AddScoped<DeviceRegistrationProcessor>();
builder.Services.AddHostedService<DeviceRegistrationWorker>();
builder.Services.AddHostedService<StarAsbCollectionWorker>();

if (builder.Environment.IsDevelopment())
{
    builder.Services.AddAuthentication(DevelopmentHeaderAuthenticationHandler.SchemeName)
        .AddScheme<Microsoft.AspNetCore.Authentication.AuthenticationSchemeOptions, DevelopmentHeaderAuthenticationHandler>(
            DevelopmentHeaderAuthenticationHandler.SchemeName, _ => { });
}
else
{
    var issuer = builder.Configuration["Authentication:Issuer"]
        ?? throw new InvalidOperationException("Authentication:Issuer must be configured outside Development.");
    var audience = builder.Configuration["Authentication:Audience"]
        ?? throw new InvalidOperationException("Authentication:Audience must be configured outside Development.");
    builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
        .AddJwtBearer(options =>
        {
            options.Authority = issuer;
            options.Audience = audience;
            options.RequireHttpsMetadata = true;
            options.MapInboundClaims = false;
            options.Events = new JwtBearerEvents
            {
                OnTokenValidated = context =>
                {
                    var issuer = context.SecurityToken?.Issuer;
                    if (!string.IsNullOrWhiteSpace(issuer) && context.Principal?.Identity is ClaimsIdentity identity && !identity.HasClaim("iss", issuer))
                        identity.AddClaim(new Claim("iss", issuer));
                    return Task.CompletedTask;
                }
            };
        });
}

builder.Services.AddAuthorization();
builder.Services.AddCors(options => options.AddPolicy("web", policy =>
{
    var origin = builder.Configuration["Web:Origin"] ?? (builder.Environment.IsDevelopment() ? "http://localhost:5173" : null);
    if (!string.IsNullOrWhiteSpace(origin))
        policy.WithOrigins(origin).AllowAnyHeader().AllowAnyMethod();
}));

var app = builder.Build();
app.UseExceptionHandler();
app.UseHttpsRedirection();
app.UseCors("web");
app.UseAuthentication();
app.UseAuthorization();
app.MapGet("/health/live", () => Results.Ok(new { status = "live" })).AllowAnonymous();
app.MapGet("/health/ready", async (StarFleetDbContext db, CancellationToken ct) =>
{
    var ready = await db.Database.CanConnectAsync(ct);
    return ready ? Results.Ok(new { status = "ready" }) : Results.StatusCode(503);
}).AllowAnonymous();
app.MapOpenApi().AllowAnonymous();

var api = app.MapGroup("/api/v1").RequireAuthorization();
api.MapOrganizationEndpoints();
api.MapOrganizationTeamEndpoints();
api.MapLocationEndpoints();
api.MapStationEndpoints();
api.MapPlatformEndpoints();
api.MapDeviceEndpoints();
api.MapMonitoringAlertEndpoints();
api.MapDeviceRegistrationEndpoints();
api.MapSmcsConfigurationEndpoints();
api.MapConfigurationEndpoints();
api.MapAuditEndpoints();
api.MapStarSmcsOAuthEndpoints();
app.MapStarSmcsOAuthEndpoints();

app.Run();

public partial class Program { }
