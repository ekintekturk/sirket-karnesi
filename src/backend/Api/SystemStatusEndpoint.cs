using Microsoft.AspNetCore.Http.HttpResults;
using SirketKarnesi.Application.Abstractions;
using SirketKarnesi.Application.SystemStatus;

namespace SirketKarnesi.Api;

public sealed record SystemStatusResponse(string Status);

internal static class SystemStatusEndpoint
{
    public static void MapSystemStatus(this IEndpointRouteBuilder routes) =>
        routes.MapGet("/api/system/status", GetAsync)
            .WithName("GetSystemStatus")
            .AllowAnonymous()
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

    private static async Task<Results<Ok<SystemStatusResponse>, ProblemHttpResult>> GetAsync(
        IDispatcher dispatcher, CancellationToken cancellationToken)
    {
        var result = await dispatcher.SendAsync(new GetSystemStatusQuery(), cancellationToken);
        return result is { IsSuccess: true, Value.DatabaseReachable: true }
            ? TypedResults.Ok(new SystemStatusResponse("ready"))
            : TypedResults.Problem(statusCode: StatusCodes.Status503ServiceUnavailable, title: "Service unavailable");
    }
}
