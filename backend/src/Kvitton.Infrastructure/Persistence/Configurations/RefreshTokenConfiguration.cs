using Kvitton.Infrastructure.Identity;
using Kvitton.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kvitton.Infrastructure.Persistence.Configurations;

public class RefreshTokenConfiguration : IEntityTypeConfiguration<RefreshToken>
{
    public void Configure(EntityTypeBuilder<RefreshToken> builder)
    {
        builder.ToTable("RefreshTokens");

        builder.HasKey(t => t.Id);

        builder.Property(t => t.TokenHash)
            .HasColumnType("binary(32)")
            .IsRequired();

        builder.Property(t => t.ExpiresAtUtc).IsRequired();
        builder.Property(t => t.CreatedAtUtc).IsRequired();

        builder.Property(t => t.CreatedByIp)
            .HasMaxLength(45)
            .IsUnicode(false)
            .IsRequired();

        builder.Property(t => t.DeviceLabel)
            .HasMaxLength(120);

        builder.Property(t => t.IsPersistent).IsRequired();

        builder.HasIndex(t => new { t.UserId, t.SessionKey, t.RevokedAtUtc });

        builder.HasIndex(t => t.TokenHash).IsUnique();

        builder.HasIndex(t => new { t.UserId, t.RevokedAtUtc });

        builder.HasIndex(t => t.ReplacedByTokenId);

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(t => t.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<RefreshToken>()
            .WithMany()
            .HasForeignKey(t => t.ReplacedByTokenId)
            .OnDelete(DeleteBehavior.NoAction);
    }
}
