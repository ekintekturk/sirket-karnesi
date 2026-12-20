using System.Collections.Concurrent;
using Microsoft.Extensions.DependencyInjection;
using SirketKarnesi.Application.Abstractions;
using SirketKarnesi.Domain.Common;

namespace SirketKarnesi.Application.Pipeline;

internal sealed class Dispatcher(IServiceProvider services) : IDispatcher
{
    private static readonly ConcurrentDictionary<Type, object> Invokers = new();

    public Task<Result<TResponse>> SendAsync<TResponse>(
        IRequest<TResponse> request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var invoker = (Invoker<TResponse>)Invokers.GetOrAdd(
            request.GetType(),
            static type => Activator.CreateInstance(
                typeof(Invoker<,>).MakeGenericType(type, typeof(TResponse)))!);
        return invoker.InvokeAsync(services, request, cancellationToken);
    }

    private abstract class Invoker<TResponse>
    {
        public abstract Task<Result<TResponse>> InvokeAsync(
            IServiceProvider services, IRequest<TResponse> request, CancellationToken cancellationToken);
    }

    private sealed class Invoker<TRequest, TResponse> : Invoker<TResponse>
        where TRequest : IRequest<TResponse>
    {
        public override Task<Result<TResponse>> InvokeAsync(
            IServiceProvider services, IRequest<TResponse> request, CancellationToken cancellationToken)
        {
            var typed = (TRequest)request;
            var handler = services.GetRequiredService<IRequestHandler<TRequest, TResponse>>();
            Func<CancellationToken, Task<Result<TResponse>>> next = ct => handler.HandleAsync(typed, ct);
            foreach (var behavior in services
                .GetServices<IPipelineBehavior<TRequest, TResponse>>()
                .Reverse())
            {
                var inner = next;
                next = ct => behavior.HandleAsync(typed, inner, ct);
            }

            return next(cancellationToken);
        }
    }
}
