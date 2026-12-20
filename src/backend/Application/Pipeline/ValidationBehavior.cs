using FluentValidation;
using SirketKarnesi.Application.Abstractions;
using SirketKarnesi.Domain.Common;

namespace SirketKarnesi.Application.Pipeline;

internal sealed class ValidationBehavior<TRequest, TResponse>(IEnumerable<IValidator<TRequest>> validators)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : IRequest<TResponse>
{
    public async Task<Result<TResponse>> HandleAsync(
        TRequest request,
        Func<CancellationToken, Task<Result<TResponse>>> next,
        CancellationToken cancellationToken)
    {
        foreach (var validator in validators)
        {
            var outcome = await validator.ValidateAsync(request, cancellationToken);
            if (!outcome.IsValid)
            {
                return Result<TResponse>.Failure(new Error(
                    "validation", string.Join(" ", outcome.Errors.Select(e => e.ErrorMessage))));
            }
        }

        return await next(cancellationToken);
    }
}
