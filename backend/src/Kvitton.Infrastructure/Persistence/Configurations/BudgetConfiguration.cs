using Kvitton.Domain.Budgets;
using Kvitton.Domain.Categories;
using Kvitton.Domain.Receipts;
using Kvitton.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kvitton.Infrastructure.Persistence.Configurations;

public sealed class BudgetConfiguration : IEntityTypeConfiguration<Budget>
{
    private const string AmountLimitProperty = "AmountLimitAmount";

    public void Configure(EntityTypeBuilder<Budget> builder)
    {
        builder.ToTable("Budgets");

        builder.HasKey(b => b.Id);

        builder.Property(b => b.Id).ValueGeneratedNever();

        builder.Property(b => b.UserId).IsRequired();

        builder.Property(b => b.CategoryId);

        builder.Property(b => b.PeriodType).HasColumnType("tinyint").IsRequired();

        builder.Property<decimal>(AmountLimitProperty)
            .HasColumnName("AmountLimit")
            .HasColumnType("decimal(18,2)")
            .IsRequired();

        builder.Property(b => b.CurrencyCode)
            .HasColumnType($"char({Money.CurrencyCodeLength})")
            .IsRequired();

        builder.Property(b => b.StartDate).HasColumnType("date").IsRequired();

        builder.Property(b => b.IsActive).IsRequired();

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(b => b.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<Category>()
            .WithMany()
            .HasForeignKey(b => b.CategoryId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
