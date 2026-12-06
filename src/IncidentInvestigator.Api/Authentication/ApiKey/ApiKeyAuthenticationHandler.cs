using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using IncidentInvestigator.Api.Configurations;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace IncidentInvestigator.Api.Authentication.ApiKey;

public sealed class ApiKeyAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder,
    IOptions<AuthOptions> auth, IHostEnvironment env)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "ApiKey";
    public const string Header = "X-Api-Key";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var o = auth.Value;
        if (o.Keys.Count == 0)
        {
            if (env.IsDevelopment() && o.AllowAnonymousInDevelopment)
                return Task.FromResult(AuthenticateResult.Success(Ticket("anonymous-dev", [Roles.Investigator])));
            return Task.FromResult(AuthenticateResult.Fail("No API keys are configured."));
        }
        if (!Request.Headers.TryGetValue(Header, out var provided) || string.IsNullOrEmpty(provided))
            return Task.FromResult(AuthenticateResult.NoResult());

        var presented = Encoding.UTF8.GetBytes(provided.ToString());
        foreach (var k in o.Keys.Where(k => !string.IsNullOrEmpty(k.Key)))
            if (CryptographicOperations.FixedTimeEquals(SHA256.HashData(presented), SHA256.HashData(Encoding.UTF8.GetBytes(k.Key))))
                return Task.FromResult(AuthenticateResult.Success(Ticket(k.Name, k.Roles)));
        return Task.FromResult(AuthenticateResult.Fail("Invalid API key."));
    }

    private AuthenticationTicket Ticket(string name, IEnumerable<string> roles)
    {
        var claims = new List<Claim> { new(ClaimTypes.Name, name) };
        claims.AddRange(roles.Select(r => new Claim(ClaimTypes.Role, r)));
        return new AuthenticationTicket(new ClaimsPrincipal(new ClaimsIdentity(claims, SchemeName)), SchemeName);
    }
}
