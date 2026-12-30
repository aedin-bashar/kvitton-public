using Kvitton.Domain.Categories;
using Kvitton.Domain.Common;
using Kvitton.Domain.Receipts;

namespace Kvitton.Domain.Budgets;

public sealed class Budget : AggregateRoot<BudgetId>
{
    private Budget()
    {
    }

    private Budget(
        BudgetId id,
        Guid userId,
        CategoryId? categoryId,
        BudgetPeriodType periodType,
        Money amountLimit,
        DateOnly startDate)
        : base(id)
    {
        UserId = userId;
        CategoryId = categoryId;
        PeriodType = periodType;
        AmountLimitAmount = amountLimit.Amount;
        CurrencyCode = amountLimit.CurrencyCode;
        StartDate = startDate;
        IsActive = true;
    }

    public Guid UserId { get; private set; }

    public CategoryId? CategoryId { get; private set; }

    public BudgetPeriodType PeriodType { get; private set; }

    public string CurrencyCode { get; private set; } = string.Empty;

    public DateOnly StartDate { get; private set; }

    public bool IsActive { get; private set; }

    public Money AmountLimit => Money.From(AmountLimitAmount, CurrencyCode);

    private decimal AmountLimitAmount { get; set; }

    public static Budget Create(
        BudgetId id,
        Guid userId,
        CategoryId? categoryId,
        BudgetPeriodType periodType,
        Money amountLimit,
        DateOnly startDate)
    {
        ArgumentNullException.ThrowIfNull(amountLimit);

        return new Budget(
            id,
            RequireUser(userId),
            categoryId,
            RequirePeriodType(periodType),
            RequirePositiveLimit(amountLimit),
            RequireStartDate(startDate));
    }

    public void Revise(CategoryId? categoryId, BudgetPeriodType periodType, Money amountLimit)
    {
        ArgumentNullException.ThrowIfNull(amountLimit);
        RequirePeriodType(periodType);
        RequirePositiveLimit(amountLimit);

        if (!string.Equals(amountLimit.CurrencyCode, CurrencyCode, StringComparison.Ordinal))
        {
            throw new CurrencyMismatchException(CurrencyCode, amountLimit.CurrencyCode);
        }

        CategoryId = categoryId;
        PeriodType = periodType;
        AmountLimitAmount = amountLimit.Amount;
    }

    public void Activate() => IsActive = true;

    public void Deactivate() => IsActive = false;

    public BudgetProgress ProgressAt(Money spentThisPeriod, DateOnly asOf) =>
        BudgetProgress.Of(this, spentThisPeriod, asOf);

    private static Guid RequireUser(Guid userId)
    {
        if (userId == Guid.Empty)
        {
            throw new ArgumentException("A budget must belong to a real user.", nameof(userId));
        }

        return userId;
    }

    private static BudgetPeriodType RequirePeriodType(BudgetPeriodType periodType)
    {
        if (!Enum.IsDefined(periodType))
        {
            throw new ArgumentOutOfRangeException(
                nameof(periodType),
                periodType,
                "A budget period is either monthly or weekly (spec §7.8).");
        }

        return periodType;
    }

    private static Money RequirePositiveLimit(Money amountLimit)
    {
        if (amountLimit.Amount <= decimal.Zero)
        {
            throw new ArgumentOutOfRangeException(
                nameof(amountLimit),
                amountLimit.Amount,
                "A budget limit must be a positive amount — a ceiling of zero is not a budget.");
        }

        return amountLimit;
    }

    private static DateOnly RequireStartDate(DateOnly startDate)
    {
        if (startDate == default)
        {
            throw new ArgumentException(
                "A budget needs a real start date (spec §7.8).",
                nameof(startDate));
        }

        return startDate;
    }
}
