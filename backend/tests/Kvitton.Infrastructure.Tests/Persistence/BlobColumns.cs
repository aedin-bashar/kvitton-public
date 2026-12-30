using Kvitton.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Kvitton.Infrastructure.Tests.Persistence;

internal static class BlobColumns
{
    internal static IReadOnlyList<string> All { get; } = Discover();

    internal static void AreNotSelectedBy(IQueryable query)
    {
        ArgumentNullException.ThrowIfNull(query);

        AreNotSelectedBy(query.ToQueryString());
    }

    internal static void AreNotSelectedBy(string sql)
    {
        ArgumentNullException.ThrowIfNull(sql);

        foreach (var column in All)
        {
            if (sql.Contains($"[{column}]", StringComparison.Ordinal))
            {
                Assert.Fail(
                    $"The query selects the blob column [{column}]. Spec §7.3 allows that only when "
                    + $"the endpoint is serving the image itself, and then only through "
                    + $"IReceiptImageStore.{Environment.NewLine}{Environment.NewLine}{sql}");
            }
        }
    }

    private static IReadOnlyList<string> Discover()
    {
        var options = new DbContextOptionsBuilder<KvittonDbContext>()
            .UseSqlServer()
            .Options;

        using var context = new KvittonDbContext(options);

        return
        [
            .. context.Model.GetEntityTypes()
                .SelectMany(entity => entity.GetProperties())
                .Where(property =>
                    property.GetColumnType()?.StartsWith("varbinary(max)", StringComparison.OrdinalIgnoreCase) == true)
                .Select(property => property.GetColumnName())
                .Distinct(StringComparer.Ordinal)
                .OrderBy(name => name, StringComparer.Ordinal),
        ];
    }
}
