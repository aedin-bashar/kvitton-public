using System.Text;
using Kvitton.Domain.Categories;
using Kvitton.Domain.Receipts;

namespace Kvitton.Application.Export;

internal static class ReceiptArchiveManifestWriter
{
    private static readonly string[] Header =
    [
        "Kvitto-ID",
        "Bildfil",
        "Inköpsdatum",
        "Butik",
        "Kategori",
        "Status",
        "Valuta",
        "Delsumma",
        "Moms",
        "Dricks",
        "Totalt",
        "Företagsutlägg",
    ];

    public static string Write(
        IReadOnlyList<ReceiptExportRow> rows,
        IReadOnlyDictionary<CategoryId, string> categoryNames,
        IReadOnlyDictionary<ReceiptId, string> imagePaths)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(categoryNames);
        ArgumentNullException.ThrowIfNull(imagePaths);

        var builder = new StringBuilder();

        Csv.AppendRow(builder, Header);

        foreach (var receipt in rows)
        {
            var category = receipt.CategoryId is { } id && categoryNames.TryGetValue(id, out var name)
                ? name
                : null;

            Csv.AppendRow(builder,
            [
                receipt.ReceiptId.Value.ToString(),
                imagePaths.TryGetValue(receipt.ReceiptId, out var path) ? path : null,
                Csv.Date(receipt.TransactionDate),
                Csv.Text(receipt.MerchantName),
                Csv.Text(category),
                receipt.Status.ToString(),
                Csv.Text(receipt.CurrencyCode),
                Csv.Number(receipt.Subtotal),
                Csv.Number(receipt.Tax),
                Csv.Number(receipt.Tip),
                Csv.Number(receipt.Total),
                receipt.IsBusinessExpense ? "Ja" : "Nej",
            ]);
        }

        return builder.ToString();
    }
}
