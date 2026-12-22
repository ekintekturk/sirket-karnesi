using Microsoft.AspNetCore.Http.HttpResults;
using SirketKarnesi.Application.Abstractions;
using SirketKarnesi.Application.Identity;

namespace SirketKarnesi.Api;

public sealed record SignInRequest(string Email, string Password);

public sealed record AccessResponse(string AccessToken, DateTimeOffset ExpiresAt);

public sealed record SessionResponse(Guid OrganizationId, string OrganizationName, Guid UserId, string UserName, string Role);

/// <summary>Spec 0002: sign-in, renewal and sign-out. The renewal credential lives in an httpOnly cookie.</summary>
public static class AuthEndpoints
{
    public const string CredentialCookie = "sk_renewal";
    private const string CookiePath = "/api/auth";

    public static void MapAuth(this IEndpointRouteBuilder routes)
    {
        var auth = routes.MapGroup("/api/auth").AllowAnonymous().AddEndpointFilter(RequireKnownOrigin);
        auth.MapPost("/sign-in", SignInAsync).WithName("SignIn")
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);
        auth.MapPost("/refresh", RenewAsync).WithName("RenewSession")
            .ProducesProblem(StatusCodes.Status401Unauthorized);
        auth.MapPost("/sign-out", SignOutAsync).WithName("SignOut");
        routes.MapGet("/api/session", GetSessionAsync).WithName("GetSession").RequireAuthorization()
            .ProducesProblem(StatusCodes.Status401Unauthorized);
    }

    private static async Task<Results<Ok<AccessResponse>, ProblemHttpResult>> SignInAsync(
        SignInRequest request, HttpContext context, IDispatcher dispatcher, CancellationToken cancellationToken)
    {
        var result = await dispatcher.SendAsync(
            new SignInCommand(request.Email ?? "", request.Password ?? "", Address(context)), cancellationToken);
        if (!result.IsSuccess)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Invalid sign-in request");
        }

        var outcome = result.Value;
        switch (outcome.Result)
        {
            case SignInResult.SignedIn:
                SetCredential(context, outcome.Credential!, outcome.SessionExpiresAt!.Value);
                return TypedResults.Ok(new AccessResponse(outcome.Access!.Token, outcome.Access.ExpiresAt));
            case SignInResult.Refused:
                context.Response.Headers.RetryAfter =
                    ((long)Math.Ceiling(outcome.RetryAfter.TotalSeconds)).ToString(System.Globalization.CultureInfo.InvariantCulture);
                return TypedResults.Problem(statusCode: StatusCodes.Status429TooManyRequests, title: "Too many attempts");
            case SignInResult.Unavailable:
                return TypedResults.Problem(statusCode: StatusCodes.Status503ServiceUnavailable, title: "Service unavailable");
            default:
                return TypedResults.Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Sign-in failed");
        }
    }

    private static async Task<Results<Ok<AccessResponse>, ProblemHttpResult>> RenewAsync(
        HttpContext context, IDispatcher dispatcher, CancellationToken cancellationToken)
    {
        var credential = context.Request.Cookies[CredentialCookie];
        var result = string.IsNullOrEmpty(credential)
            ? null
            : await dispatcher.SendAsync(new RenewSessionCommand(credential, Address(context)), cancellationToken);
        if (result is not { IsSuccess: true, Value.Renewed: true })
        {
            ClearCredential(context);
            return TypedResults.Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Session expired");
        }

        SetCredential(context, result.Value.Credential!, result.Value.SessionExpiresAt!.Value);
        return TypedResults.Ok(new AccessResponse(result.Value.Access!.Token, result.Value.Access.ExpiresAt));
    }

    private static async Task<NoContent> SignOutAsync(
        HttpContext context, IDispatcher dispatcher, CancellationToken cancellationToken)
    {
        if (context.Request.Cookies[CredentialCookie] is { Length: > 0 } credential)
        {
            await dispatcher.SendAsync(new SignOutCommand(credential, Address(context)), cancellationToken);
        }

        ClearCredential(context);
        return TypedResults.NoContent();
    }

    private static async Task<Results<Ok<SessionResponse>, ProblemHttpResult>> GetSessionAsync(
        IDispatcher dispatcher, CancellationToken cancellationToken)
    {
        var result = await dispatcher.SendAsync(new GetCurrentSessionQuery(), cancellationToken);
        if (!result.IsSuccess)
        {
            return TypedResults.Problem(
                statusCode: result.Error!.Code == "forbidden" ? StatusCodes.Status403Forbidden : StatusCodes.Status404NotFound);
        }

        var s = result.Value;
        return TypedResults.Ok(new SessionResponse(s.OrganizationId, s.OrganizationName, s.UserId, s.UserName, s.Role.ToString()));
    }

    /// <summary>The connecting address, or the one a configured proxy forwarded (spec 0002, R4a).</summary>
    private static string Address(HttpContext context) =>
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown";

    /// <summary>Cross-site requests are refused on top of SameSite=Strict (plan 0002, risks).</summary>
    private static async ValueTask<object?> RequireKnownOrigin(
        EndpointFilterInvocationContext invocation, EndpointFilterDelegate next)
    {
        var context = invocation.HttpContext;
        var allowed = context.RequestServices.GetRequiredService<IConfiguration>()["Auth:AllowedOrigins"]?
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) ?? [];
        return context.Request.Headers.Origin is { Count: 1 } origin && allowed.Contains((string?)origin, StringComparer.Ordinal)
            ? await next(invocation)
            : TypedResults.Problem(statusCode: StatusCodes.Status403Forbidden, title: "Unknown origin");
    }

    private static void SetCredential(HttpContext context, IssuedCredential credential, DateTimeOffset expires) =>
        context.Response.Cookies.Append(CredentialCookie, credential.Value, new CookieOptions
        {
            HttpOnly = true,
            Secure = true,
            SameSite = SameSiteMode.Strict,
            Path = CookiePath,
            Expires = expires,
            IsEssential = true,
        });

    private static void ClearCredential(HttpContext context) =>
        context.Response.Cookies.Delete(CredentialCookie, new CookieOptions
        {
            HttpOnly = true,
            Secure = true,
            SameSite = SameSiteMode.Strict,
            Path = CookiePath,
        });
}
