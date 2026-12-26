namespace SirketKarnesi.Domain.Jobs;

public enum AllocationKind
{
    OneOff,
    EqualInstallments,
    MonthlyRecurring,
}

/// <summary>Spec 0007, R4: how a contract amount is spread over months.</summary>
public sealed record AllocationTemplate
{
    public const int MinInstallments = 2;
    public const int MaxInstallments = 60;
    public const int MaxMonths = 60;

    private AllocationTemplate(AllocationKind kind, int installments, decimal monthlyAmount, Month? endMonth)
    {
        Kind = kind;
        Installments = installments;
        MonthlyAmount = monthlyAmount;
        EndMonth = endMonth;
    }

    public AllocationKind Kind { get; }

    /// <summary>Equal installments only.</summary>
    public int Installments { get; }

    /// <summary>Monthly recurring only.</summary>
    public decimal MonthlyAmount { get; }

    /// <summary>Monthly recurring only.</summary>
    public Month? EndMonth { get; }

    public static AllocationTemplate OneOff { get; } = new(AllocationKind.OneOff, 1, 0m, null);

    public static AllocationTemplate Equal(int installments) => new(AllocationKind.EqualInstallments, installments, 0m, null);

    public static AllocationTemplate Monthly(decimal monthlyAmount, Month endMonth) =>
        new(AllocationKind.MonthlyRecurring, 0, monthlyAmount, endMonth);

    /// <summary>The contract amount: the given amount, or for monthly recurring the monthly amount times the months.</summary>
    public decimal ContractAmount(decimal givenAmount, Month start) => Kind == AllocationKind.MonthlyRecurring
        ? MonthlyAmount * Month.Count(start, EndMonth!.Value)
        : givenAmount;

    /// <summary>Field → reason; empty when valid. The contract amount's own limits are the job's (R2).</summary>
    public Dictionary<string, string> Check(decimal givenAmount, Month start)
    {
        var errors = new Dictionary<string, string>();
        switch (Kind)
        {
            case AllocationKind.EqualInstallments when Installments is < MinInstallments or > MaxInstallments:
                errors["installments"] = "2 to 60";
                break;
            case AllocationKind.EqualInstallments when Job.IsValidAmount(givenAmount)
                && Split(givenAmount, Installments).Any(amount => amount <= 0):
                errors["installments"] = "too many installments for the amount";
                break;
            case AllocationKind.MonthlyRecurring:
                if (!Job.IsValidAmount(MonthlyAmount))
                {
                    errors["monthlyAmount"] = "whole lira above zero";
                }

                var months = Month.Count(start, EndMonth!.Value);
                if (months == 0)
                {
                    errors["endMonth"] = "before the start month";
                }
                else if (months > MaxMonths)
                {
                    errors["endMonth"] = "at most 60 months";
                }
                else if (Job.IsValidAmount(MonthlyAmount) && !Job.IsValidAmount(MonthlyAmount * months))
                {
                    errors["amount"] = "the total is over the limit";
                }

                break;
        }

        return errors;
    }

    /// <summary>BR-12: the lines from the start month; they add up exactly to <paramref name="amount"/>.</summary>
    public IReadOnlyList<PlannedLine> Allocate(decimal amount, Month start) => Kind switch
    {
        AllocationKind.OneOff => [new PlannedLine(start, amount)],
        AllocationKind.EqualInstallments => Split(amount, Installments).Select((a, i) => new PlannedLine(start.Plus(i), a)).ToList(),
        _ => Enumerable.Range(0, Month.Count(start, EndMonth!.Value)).Select(i => new PlannedLine(start.Plus(i), MonthlyAmount)).ToList(),
    };

    /// <summary>Each share rounded half away from zero to the kuruş; the remainder on the last.</summary>
    private static decimal[] Split(decimal amount, int parts)
    {
        var share = decimal.Round(amount / parts, 2, MidpointRounding.AwayFromZero);
        var shares = Enumerable.Repeat(share, parts).ToArray();
        shares[^1] = amount - (share * (parts - 1));
        return shares;
    }
}
