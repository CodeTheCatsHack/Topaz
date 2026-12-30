using System.Globalization;
using System.IO.Compression;
using System.Xml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using Parser;
using Scaffold.Model;

namespace Topaz.Demo;

internal sealed class WorkbookReader : MeasureReader
{
    public const int MaxBytes = 1_048_576;
    private readonly Dictionary<(int Row, int Col), string> cells = [];
    protected override int LastColumn { get; }
    protected override object? GetValue(int row, int column) => cells.GetValueOrDefault((row, column));

    public static Measure Read(Stream stream)
    {
        if (stream.Length is 0 or > MaxBytes)
            throw new FormatException("Выберите непустой XLSX до 1 МиБ.");

        WorkbookReader reader;
        try
        {
            using (var zip = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true))
            {
                if (zip.Entries.Count > 128 || zip.Entries.Any(e => e.Length > 4 * MaxBytes)
                    || zip.Entries.Sum(e => e.Length) > 4 * MaxBytes)
                    throw new FormatException("Содержимое книги превышает лимит 4 МиБ или 128 частей.");
            }
            stream.Position = 0;
            using var book = SpreadsheetDocument.Open(stream, false,
                new OpenSettings { MaxCharactersInPart = 4 * MaxBytes });
            reader = new WorkbookReader(book);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or OpenXmlPackageException or XmlException
            or ArgumentException or InvalidOperationException or NotSupportedException or KeyNotFoundException)
        {
            throw new FormatException("Не удалось открыть XLSX. Проверьте формат и целостность книги.", ex);
        }
        return reader.ParseMeasure();
    }

    private WorkbookReader(SpreadsheetDocument book)
    {
        var part = book.WorkbookPart;
        var sheets = part?.Workbook?.Sheets?.Elements<Sheet>().ToList();
        if (book.DocumentType != DocumentFormat.OpenXml.SpreadsheetDocumentType.Workbook ||
            part is null || sheets?.Count != 1 || sheets[0].Id?.Value is not string id ||
            !part.TryGetPartById(id, out var item) || item is not WorksheetPart { Worksheet: { } worksheet })
            throw new FormatException("Нужна книга XLSX с одним листом измерений.");

        var strings = part.SharedStringTablePart?.SharedStringTable?.Elements<SharedStringItem>()
            .Select(s => s.InnerText).ToArray() ?? [];
        foreach (var cell in worksheet.Descendants<Cell>())
        {
            if (cell.CellFormula is not null)
                throw new FormatException("Формулы не поддерживаются. Вставьте значения.");
            var text = cell.InlineString?.InnerText ?? cell.CellValue?.Text;
            if (string.IsNullOrWhiteSpace(text)) continue;
            if (cell.DataType?.Value == CellValues.SharedString)
            {
                if (!int.TryParse(text, out int index) || index < 0 || index >= strings.Length)
                    throw new FormatException("Неверная ссылка на строку XLSX.");
                text = strings[index];
            }
            else if (cell.DataType?.Value is { } type && type != CellValues.Number &&
                     type != CellValues.InlineString && type != CellValues.String)
                throw new FormatException("Поддерживаются только текст и числа.");

            var address = cell.CellReference?.Value ?? "";
            int col = 0, pos = 0;
            while (pos < address.Length && address[pos] is >= 'A' and <= 'Z' && col <= 64)
                col = col * 26 + address[pos++] - 'A' + 1;
            if (col is < 1 or > 64 || !int.TryParse(address.AsSpan(pos), NumberStyles.None,
                CultureInfo.InvariantCulture, out var row) || row is < 1 or > 100 || text.Length > 256)
                throw new FormatException("Лимит демо — 100 строк, 64 столбца и 256 символов в ячейке.");
            if (!cells.TryAdd((row, col), text))
                throw new FormatException("Адрес ячейки повторяется.");
            LastColumn = Math.Max(LastColumn, col);
        }
    }
}
