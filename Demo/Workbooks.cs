using System.Globalization;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;

namespace Topaz.Demo;

internal static class Workbooks
{
    public const string Mime = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    public static byte[] Example()
    {
        // Column D is deliberately absent. Columns after it must still be imported.
        var sheet = new SheetData(
            Line(1, "TOPAZ   /   Синтетический протокол DEMO-01"),
            Line(5, "Учебная сеть"), Line(6, "Лаборатория"), Line(7, "(ДЕМО)"),
            Line(8, "Учебная лаборатория связи"), Line(10, "DEMO-01"),
            Line(13, "Дата проведения контроля с 14.06.2026 по 16.06.2026"),
            Line(14, "Место проведения контроля:".PadRight(27) + "Город N"),
            Line(15, "Условия проведения контроля:".PadRight(29) + "Пешеходный маршрут"),
            Line(16, "Оборудование:".PadRight(27) + "Стенд LTE-01"),
            Line(18, "Объект измерения", "Ед.", "Север · Вокзал", null, "Север · Парк", "Центр · Площадь",
                "Центр · Рынок", "Юг · Набережная", "Юг · Шоссе"),
            Line(19, "Неуспешные вызовы", "%", 0.8, null, 1.2, 0.5, 2.4, 0.6, 3.2),
            Line(20, "Обрывы соединений", "%", 0.4, null, 0.6, 0.3, 1.1, 0.2, 1.5),
            Line(21, "Разборчивость речи", "MOS", 4.2, null, 3.9, 4.4, 3.7, 4.3, 3.5),
            Line(22, "Низкая разборчивость", "%", 1, null, 2, 0.5, 3, 1, 4),
            Line(24, "Недоставленные SMS", "%", 1, null, 2, 0, 3, 1, 4),
            Line(25, "Время доставки SMS", "с", 2.3, null, 3.1, 1.9, 4.4, 2.1, 5.2),
            Line(27, "Неуспешные сессии HTTP", "%", 1, null, 2, 0, 4, 1, 5),
            Line(28, "Отдача", "кбит/с", 12500, null, 8400, 16100, 6200, 14200, 5100),
            Line(29, "Загрузка", "кбит/с", 48000, null, 32000, 63500, 24500, 54000, 18000),
            Line(30, "Время сессии", "с", 3.5, null, 5.1, 2.6, 6.7, 3.2, 8.9),
            Line(32, "Тестовые вызовы", "шт.", 250, null, 250, 400, 250, 500, 250),
            Line(33, "Речевые последовательности", "шт.", 500, null, 500, 800, 500, 1000, 500),
            Line(34, "Низкие оценки MOS", "шт.", 5, null, 10, 4, 15, 10, 20),
            Line(35, "Отправлено SMS", "шт.", 100, null, 100, 100, 100, 100, 100),
            Line(36, "Попытки HTTP", "шт.", 100, null, 100, 100, 100, 100, 100),
            Line(37, "Тестовые сессии", "шт.", 99, null, 98, 100, 96, 99, 95));
        return Write("Протокол", sheet);
    }

    public static byte[] Report(string caption, IReadOnlyList<Site> sites)
    {
        var sheet = new SheetData(
            Line(1, "TOPAZ   /   Отчёт по выборке"),
            Line(2, caption),
            Line(3, "Объектов", sites.Count),
            Line(4, "Средняя загрузка, Мбит/с", sites.Average(x => x.Download)),
            Line(5, "Тестовые вызовы", sites.Sum(x => (long)x.Calls)),
            Line(7, "Объект", "Загрузка, Мбит/с", "Отдача, Мбит/с", "Неуспешные вызовы, %",
                "Речь, MOS", "Потери SMS, %", "Вызовы, шт."));
        uint row = 8;
        foreach (var site in sites)
            sheet.Append(Line(row++, site.Name, site.Download, site.Upload, site.Failures, site.Mos, site.Sms, site.Calls));
        return Write("Отчёт", sheet);
    }

    private static Row Line(uint index, params object?[] values)
    {
        var row = new Row { RowIndex = index };
        for (int i = 0; i < values.Length; i++)
        {
            if (values[i] is not { } value) continue;
            var cell = new Cell { CellReference = $"{(char)('A' + i)}{index}" };
            if (value is string text)
            {
                cell.DataType = CellValues.InlineString;
                cell.InlineString = new InlineString(new Text(text));
            }
            else
                cell.CellValue = new CellValue(Convert.ToString(value, CultureInfo.InvariantCulture)!);
            row.Append(cell);
        }
        return row;
    }

    private static byte[] Write(string title, SheetData data)
    {
        using var buffer = new MemoryStream();
        using (var doc = SpreadsheetDocument.Create(buffer, SpreadsheetDocumentType.Workbook))
        {
            var book = doc.AddWorkbookPart();
            var page = book.AddNewPart<WorksheetPart>();
            var columns = new Columns(
                new Column { Min = 1, Max = 1, Width = 38, CustomWidth = true },
                new Column { Min = 2, Max = 9, Width = 25, CustomWidth = true });
            page.Worksheet = new Worksheet(columns, data);
            book.Workbook = new Workbook(new Sheets(new Sheet
            {
                Id = book.GetIdOfPart(page), SheetId = 1, Name = title
            }));
        }
        return buffer.ToArray();
    }
}
