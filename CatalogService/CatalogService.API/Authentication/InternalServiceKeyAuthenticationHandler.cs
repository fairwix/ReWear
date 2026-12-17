using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace CatalogService.API.Authentication;

public class InternalServiceKeyAuthenticationHandler : AuthenticationHandler<AuthenticationSchemeOptions>
{
    public const string CartScheme = "CartServiceKey";
    public const string OrderScheme = "OrderServiceKey";
    public const string HeaderName = "X-Service-Key";

    private readonly IConfiguration _configuration;

    public InternalServiceKeyAuthenticationHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder,
        IConfiguration configuration)
        : base(options, logger, encoder)
    {
        _configuration = configuration;
    }

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var expectedKey = _configuration[$"InternalApi:{Scheme.Name}"];
        if (string.IsNullOrWhiteSpace(expectedKey) ||
            !Request.Headers.TryGetValue(HeaderName, out var suppliedKeys) ||
            suppliedKeys.Count != 1 ||
            string.IsNullOrWhiteSpace(suppliedKeys[0]))
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        var expectedHash = SHA256.HashData(Encoding.UTF8.GetBytes(expectedKey));
        var suppliedHash = SHA256.HashData(Encoding.UTF8.GetBytes(suppliedKeys[0]!));
        if (!CryptographicOperations.FixedTimeEquals(expectedHash, suppliedHash))
        {
            return Task.FromResult(AuthenticateResult.Fail("Invalid service key."));
        }

        var identity = new ClaimsIdentity([new Claim(ClaimTypes.Name, Scheme.DisplayName ?? Scheme.Name)], Scheme.Name);
        var ticket = new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name);
        return Task.FromResult(AuthenticateResult.Success(ticket));
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        Response.Headers.WWWAuthenticate = Scheme.Name;
        return base.HandleChallengeAsync(properties);
    }
}
