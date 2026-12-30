using ClosedXML.Excel;
using Kvitton.Domain.Categories;

namespace Kvitton.Application.Export;

internal static class ReceiptXlsxWriter
{
    private const string ReceiptsSheetName = "Kvitton";

    private const string ItemsSheetName = "Rader";

    private const string MoneyFormat = "0.00";

    private const string QuantityFormat = "0.###";

    private const string DateFormat = "yyyy-mm-dd";

    private static readonly string[] ReceiptHeader =
    [
        "Kvitto-ID",
        "Inköpsdatum",
        "Butik",
        "Kategori",
        "Valuta",
        "Delsumma",
        "Moms",
        "Dricks",
        "Totalt",
        "Företagsutlägg",
    ];

    private static readonly string[] ItemHeader =
    [
        "Kvitto-ID",
        "Radnr",
        "Artikel",
        "Antal",
        "Styckpris",
        "Radsumma",
        "Moms%",
    ];

    public static byte[] Write(
        IReadOnlyList<ReceiptExportRow> rows,
        IReadOnlyDictionary<CategoryId, string> categoryNames)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(categoryNames);

        using var workbook = new XLWorkbook();

        var receiptsSheet = workbook.AddWorksheet(ReceiptsSheetName);
        WriteHeader(receiptsSheet, ReceiptHeader);

        var itemsSheet = workbook.AddWorksheet(ItemsSheetName);
        WriteHeader(itemsSheet, ItemHeader);

        var receiptRow = 2;
        var itemRow = 2;

        foreach (var receipt in rows)
        {
            var receiptId = receipt.ReceiptId.Value.ToString();
            var category = receipt.CategoryId is { } id && categoryNames.TryGetValue(id, out var name)
                ? name
                : null;

            WriteReceiptRow(receiptsSheet, receiptRow++, receipt, receiptId, category);

            foreach (var item in receipt.Items)
            {
                WriteItemRow(itemsSheet, itemRow++, receiptId, item);
            }
        }

        AutoFilter(receiptsSheet);
        AutoFilter(itemsSheet);

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);

        return stream.ToArray();
    }

    private static void WriteHeader(IXLWorksheet sheet, IReadOnlyList<string> header)
    {
        for (var column = 0; column < header.Count; column++)
        {
            sheet.Cell(1, column + 1).Value = header[column];
        }

        sheet.Row(1).Style.Font.Bold = true;
        sheet.SheetView.FreezeRows(1);
    }

    private static void WriteReceiptRow(
        IXLWorksheet sheet,
        int row,
        ReceiptExportRow receipt,
        string receiptId,
        string? category)
    {
        sheet.Cell(row, 1).Value = receiptId;
        SetDate(sheet.Cell(row, 2), receipt.TransactionDate);
        sheet.Cell(row, 3).Value = receipt.MerchantName ?? string.Empty;
        sheet.Cell(row, 4).Value = category ?? string.Empty;
        sheet.Cell(row, 5).Value = receipt.CurrencyCode ?? string.Empty;
        SetMoney(sheet.Cell(row, 6), receipt.Subtotal);
        SetMoney(sheet.Cell(row, 7), receipt.Tax);
        SetMoney(sheet.Cell(row, 8), receipt.Tip);
        SetMoney(sheet.Cell(row, 9), receipt.Total);
        sheet.Cell(row, 10).Value = receipt.IsBusinessExpense ? "Ja" : "Nej";
    }

    private static void WriteItemRow(
        IXLWorksheet sheet,
        int row,
        string receiptId,
        ReceiptExportItemRow item)
    {
        sheet.Cell(row, 1).Value = receiptId;
        sheet.Cell(row, 2).Value = item.SortOrder;
        sheet.Cell(row, 3).Value = item.Description;
        SetQuantity(sheet.Cell(row, 4), item.Quantity);
        SetMoney(sheet.Cell(row, 5), item.UnitPrice);
        SetMoney(sheet.Cell(row, 6), item.TotalPrice);
        SetQuantity(sheet.Cell(row, 7), item.VatRate);
    }

    private static void SetDate(IXLCell cell, DateOnly? value)
    {
        if (value is { } date)
        {
            cell.Value = date.ToDateTime(TimeOnly.MinValue);
            cell.Style.NumberFormat.Format = DateFormat;
        }
    }

    private static void SetMoney(IXLCell cell, decimal? value)
    {
        if (value is { } amount)
        {
            cell.Value = amount;
            cell.Style.NumberFormat.Format = MoneyFormat;
        }
    }

    private static void SetQuantity(IXLCell cell, decimal? value)
    {
        if (value is { } amount)
        {
            cell.Value = amount;
            cell.Style.NumberFormat.Format = QuantityFormat;
        }
    }

    private static void AutoFilter(IXLWorksheet sheet) => sheet.RangeUsed()?.SetAutoFilter();
}
