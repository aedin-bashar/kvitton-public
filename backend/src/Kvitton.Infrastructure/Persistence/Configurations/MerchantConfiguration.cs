using Kvitton.Domain.Categories;
using Kvitton.Domain.Merchants;
using Kvitton.Domain.Receipts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kvitton.Infrastructure.Persistence.Configurations;

public class MerchantConfiguration : IEntityTypeConfiguration<Merchant>
{
    public void Configure(EntityTypeBuilder<Merchant> builder)
    {
        builder.ToTable("Merchants");

        builder.HasKey(m => m.Id);

        builder.Property(m => m.Id).ValueGeneratedNever();

        builder.Property(m => m.CanonicalName)
            .HasMaxLength(MerchantName.MaxLength)
            .IsRequired();

        builder.Property(m => m.NormalisedKey)
            .HasMaxLength(MerchantName.MaxLength)
            .IsRequired();

        builder.Property(m => m.Address).HasMaxLength(Merchant.AddressMaxLength);
        builder.Property(m => m.PostalCode).HasMaxLength(Merchant.PostalCodeMaxLength);
        builder.Property(m => m.City).HasMaxLength(Merchant.CityMaxLength);

        builder.Property(m => m.Country)
            .HasColumnName("CountryCode")
            .HasColumnType($"char({CountryCode.Length})");

        builder.Property(m => m.GeocodeStatus).HasColumnType("tinyint").IsRequired();

        builder.Property(m => m.CreatedAtUtc).IsRequired();

        builder.Property(m => m.Latitude).HasColumnType("decimal(9,6)");
        builder.Property(m => m.Longitude).HasColumnType("decimal(9,6)");
        builder.Property(m => m.GeocodedAtUtc);
        builder.Property(m => m.DefaultCategoryId);

        builder.HasOne<Category>()
            .WithMany()
            .HasForeignKey(m => m.DefaultCategoryId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(m => m.NormalisedKey).IsUnique();

        builder.HasIndex(m => m.GeocodeStatus);
    }
}
