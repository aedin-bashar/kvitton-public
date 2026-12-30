using Kvitton.Infrastructure.Identity;
using Kvitton.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kvitton.Infrastructure.Persistence.Configurations;

public class UserProfileConfiguration : IEntityTypeConfiguration<UserProfile>
{
    public void Configure(EntityTypeBuilder<UserProfile> builder)
    {
        builder.ToTable("UserProfiles");

        builder.HasKey(p => p.Id);

        builder.Property(p => p.DisplayName)
            .HasMaxLength(120)
            .IsRequired();

        builder.Property(p => p.LanguageCode)
            .HasMaxLength(10)
            .IsUnicode(false)
            .IsRequired();

        builder.Property(p => p.CurrencyCode)
            .HasMaxLength(3)
            .IsFixedLength()
            .IsUnicode(false)
            .IsRequired();

        builder.Property(p => p.HomeCity)
            .HasMaxLength(120);

        builder.Property(p => p.HomeCountryCode)
            .HasMaxLength(2)
            .IsFixedLength()
            .IsUnicode(false);

        builder.Property(p => p.HomeLatitude).HasColumnType("decimal(9,6)");
        builder.Property(p => p.HomeLongitude).HasColumnType("decimal(9,6)");

        builder.Property(p => p.CreatedAtUtc).IsRequired();
        builder.Property(p => p.UpdatedAtUtc).IsRequired();

        builder.HasIndex(p => p.UserId).IsUnique();

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(p => p.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
