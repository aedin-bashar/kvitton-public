using Kvitton.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kvitton.Infrastructure.Persistence.Configurations;

public class AppSettingConfiguration : IEntityTypeConfiguration<AppSetting>
{
    public void Configure(EntityTypeBuilder<AppSetting> builder)
    {
        builder.ToTable("AppSettings");

        builder.HasKey(s => s.Key);

        builder.Property(s => s.Key)
            .HasMaxLength(100)
            .IsUnicode(false);

        builder.Property(s => s.Value)
            .HasMaxLength(1000)
            .IsRequired();

        builder.Property(s => s.UpdatedAtUtc).IsRequired();

        builder.Property(s => s.UpdatedByUserId);
    }
}
