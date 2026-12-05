using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace StarFleet.Api.Auth;

/// <summary>Local-only identity shim. Program registers this handler only in Development.</summary>
public sealed class DevelopmentHeaderAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "DevelopmentHeaders";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var subject = Request.Headers["X-Dev-Subject"].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(subject))
            return Task.FromResult(AuthenticateResult.NoResult());

        var issuer = Request.Headers["X-Dev-Issuer"].FirstOrDefault() ?? "https://local.star-fleet.test";
        var claims = new List<Claim>
        {
            new Claim("sub", subject),
            new Claim("iss", issuer),
            new Claim(ClaimTypes.NameIdentifier, $"{issuer}|{subject}"),
            new Claim(ClaimTypes.Name, Request.Headers["X-Dev-Name"].FirstOrDefault() ?? subject)
        };
        var email = Request.Headers["X-Dev-Email"].FirstOrDefault();
        if (!string.IsNullOrWhiteSpace(email)) claims.Add(new Claim("email", email));
        if (bool.TryParse(Request.Headers["X-Dev-Email-Verified"].FirstOrDefault(), out var verified))
            claims.Add(new Claim("email_verified", verified ? "true" : "false"));
        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, SchemeName));
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(principal, SchemeName)));
    }
}
