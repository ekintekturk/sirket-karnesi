using FluentValidation;
using SirketKarnesi.Application.Abstractions;
using SirketKarnesi.Domain.Common;
using SirketKarnesi.Domain.QuotePipeline;
using SirketKarnesi.Domain.Tenancy;

namespace SirketKarnesi.Application.QuotePipeline;

public sealed record CustomerCard(Guid Id, string Name, string? Contact, IReadOnlyList<string> Tags);

/// <summary>Saved holds the card; Existing holds the card that already has the name (spec 0005, R3).</summary>
public sealed record CustomerOutcome(CustomerCard? Saved, CustomerCard? Existing);

/// <summary>R3: any part of the name, Turkish letter case ignored, at most 10 cards.</summary>
[AllowedRoles(Role.Owner, Role.Sales, Role.Finance)]
public sealed record FindCustomersQuery(string? Search) : IRequest<IReadOnlyList<CustomerCard>>;

[AllowedRoles(Role.Owner, Role.Sales)]
public sealed record CreateCustomerCommand(string Name, string? Contact, IReadOnlyList<string>? Tags) : IRequest<CustomerOutcome>;

[AllowedRoles(Role.Owner, Role.Sales)]
public sealed record EditCustomerCommand(Guid Id, string Name, string? Contact, IReadOnlyList<string>? Tags) : IRequest<CustomerOutcome>;

internal static class Cards
{
    public const int SearchLimit = 10;

    public static CustomerCard Of(Customer customer) => new(customer.Id, customer.Name, customer.Contact, customer.Tags);

    /// <summary>A duplicate is a refusal: the endpoint answers it with the existing card, nothing saved.</summary>
    public static CustomerOutcome Outcome(Customer customer, CustomerSave outcome, Customer? existing) =>
        outcome == CustomerSave.Saved
            ? new CustomerOutcome(Of(customer), null)
            : new CustomerOutcome(null, existing is null ? null : Of(existing));

    public static Error NotFound(string what) => new("not_found", $"The {what} does not exist.");

    public static string Describe(Dictionary<string, string> errors) =>
        string.Join("; ", errors.Select(e => $"{e.Key}: {e.Value}"));
}

internal sealed class CreateCustomerValidator : AbstractValidator<CreateCustomerCommand>
{
    public CreateCustomerValidator() =>
        RuleFor(c => c).Must(c => Customer.Check(c.Name, c.Contact, c.Tags).Count == 0)
            .WithMessage(c => Cards.Describe(Customer.Check(c.Name, c.Contact, c.Tags)));
}

internal sealed class EditCustomerValidator : AbstractValidator<EditCustomerCommand>
{
    public EditCustomerValidator() =>
        RuleFor(c => c).Must(c => Customer.Check(c.Name, c.Contact, c.Tags).Count == 0)
            .WithMessage(c => Cards.Describe(Customer.Check(c.Name, c.Contact, c.Tags)));
}

internal sealed class FindCustomersHandler(IPipelineStore store) : IRequestHandler<FindCustomersQuery, IReadOnlyList<CustomerCard>>
{
    public async Task<Result<IReadOnlyList<CustomerCard>>> HandleAsync(FindCustomersQuery request, CancellationToken cancellationToken)
    {
        var term = Customer.NormalizeName(request.Search ?? string.Empty);
        var found = await store.FindCustomersAsync(term, Cards.SearchLimit, cancellationToken);
        return Result<IReadOnlyList<CustomerCard>>.Success(found.Select(Cards.Of).ToList());
    }
}

internal sealed class CreateCustomerHandler(IPipelineStore store, ICallerTenant tenant) : IRequestHandler<CreateCustomerCommand, CustomerOutcome>
{
    public async Task<Result<CustomerOutcome>> HandleAsync(CreateCustomerCommand request, CancellationToken cancellationToken)
    {
        var customer = new Customer(Guid.CreateVersion7(), tenant.TenantId!.Value, request.Name, request.Contact, request.Tags ?? []);
        var (outcome, existing) = await store.AddCustomerAsync(customer, cancellationToken);
        return Result<CustomerOutcome>.Success(Cards.Outcome(customer, outcome, existing));
    }
}

internal sealed class EditCustomerHandler(IPipelineStore store) : IRequestHandler<EditCustomerCommand, CustomerOutcome>
{
    public async Task<Result<CustomerOutcome>> HandleAsync(EditCustomerCommand request, CancellationToken cancellationToken)
    {
        if (await store.GetCustomerAsync(request.Id, cancellationToken) is not { } customer)
        {
            return Result<CustomerOutcome>.Failure(Cards.NotFound("customer"));
        }

        customer.Edit(request.Name, request.Contact, request.Tags ?? []);
        var (outcome, existing) = await store.SaveCustomerAsync(customer, cancellationToken);
        return Result<CustomerOutcome>.Success(Cards.Outcome(customer, outcome, existing));
    }
}
