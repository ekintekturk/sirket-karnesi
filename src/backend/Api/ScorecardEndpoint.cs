using Microsoft.AspNetCore.Http.HttpResults;
using SirketKarnesi.Application.Abstractions;
using SirketKarnesi.Application.Scorecard;

namespace SirketKarnesi.Api;

public sealed record ScorecardResponse(string OrganizationName, string UserName, string Role, int Year, int Month, bool IsEmpty);

/// <summary>
/// Spec 0003: the caller's scorecard. The handler binds nothing from the route, query, headers or body:
/// the organization comes from the verified token only (R3).
/// </summary>
internal static class ScorecardEndpoint
{
    public static void MapScorecard(this IEndpointRouteBuilder routes) =>
        routes.MapGet("/api/scorecard", GetAsync)
            .WithName("GetScorecard")
            .RequireAuthorization()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

    private static async Task<Results<Ok<ScorecardResponse>, ProblemHttpResult>> GetAsync(
        IDispatcher dispatcher, CancellationToken cancellationToken)
    {
        var result = await dispatcher.SendAsync(new GetScorecardQuery(), cancellationToken);
        if (!result.IsSuccess)
        {
            return TypedResults.Problem(
                statusCode: result.Error!.Code == "forbidden" ? StatusCodes.Status403Forbidden : StatusCodes.Status404NotFound);
        }

        var card = result.Value;
        return TypedResults.Ok(new ScorecardResponse(
            card.OrganizationName, card.UserName, card.Role.ToString(), card.Year, card.Month, card.IsEmpty));
    }
}
