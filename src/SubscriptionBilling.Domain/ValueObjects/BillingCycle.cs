using SubscriptionBilling.Domain.SeedWork;

namespace SubscriptionBilling.Domain.ValueObjects;

/// <summary>
/// The length of a billing period. Implemented as a value object rather than
/// a raw enum so we can keep the "advance a date" logic co-located with the type.
/// </summary>
public sealed class BillingCycle : ValueObject
{
    public static readonly BillingCycle Monthly = new(nameof(Monthly));
    public static readonly BillingCycle Yearly = new(nameof(Yearly));

    public string Name { get; }

    private BillingCycle(string name) => Name = name;

    public static BillingCycle FromName(string name) => name switch
    {
        nameof(Monthly) => Monthly,
        nameof(Yearly) => Yearly,
        _ => throw new DomainException($"Unknown billing cycle '{name}'.")
    };

    /// <summary>
    /// Returns the end of the billing period that starts at <paramref name="periodStartUtc"/>.
    /// Counting from the anchor (the activation date) rather than from the previous period
    /// keeps the billing day stable: Jan 31 bills on Feb 28 and then on Mar 31, not Mar 28.
    /// </summary>
    public DateTime PeriodEnd(DateTime anchorUtc, DateTime periodStartUtc)
    {
        var elapsedYears = periodStartUtc.Year - anchorUtc.Year;
        if (this == Yearly)
        {
            return anchorUtc.AddYears(elapsedYears + 1);
        }

        var elapsedMonths = elapsedYears * 12 + periodStartUtc.Month - anchorUtc.Month;
        return anchorUtc.AddMonths(elapsedMonths + 1);
    }

    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Name;
    }

    public override string ToString() => Name;
}
