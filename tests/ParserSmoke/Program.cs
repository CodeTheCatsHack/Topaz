using OfficeOpenXml;
using Parser;

ExcelPackage.LicenseContext = LicenseContext.NonCommercial;
var folder = Directory.CreateTempSubdirectory("topaz-parser-");
try
{
    var fixture = Path.Combine(folder.FullName, "demo.XLSX");
    WriteFixture(fixture, badMetric: false);
    using (var interpreter = new Interpreter(fixture))
    {
        var measure = interpreter.ParseMeasure()
            ?? throw new Exception("The synthetic workbook produced no measurement.");
        if (!measure.MeasureGroups.Select(group => group.MeasureSubject).SequenceEqual(["Synthetic A", "Synthetic B"]))
            throw new Exception("The blank spacer column interrupted import.");
    }

    var malformed = Path.Combine(folder.FullName, "malformed.xlsx");
    WriteFixture(malformed, badMetric: true);
    try
    {
        using var interpreter = new Interpreter(malformed);
        interpreter.ParseMeasure();
        throw new Exception("Malformed metrics silently returned a partial import.");
    }
    catch (FormatException error) when (error.Message.Contains("5", StringComparison.Ordinal))
    {
        Console.WriteLine("PASS: case-insensitive XLSX, spacer columns, explicit malformed metric rejection.");
    }
}
finally
{
    folder.Delete(recursive: true);
}

static void WriteFixture(string path, bool badMetric)
{
    using var package = new ExcelPackage();
    var sheet = package.Workbook.Worksheets.Add("Synthetic");
    sheet.Cells[13, 1].Value = "Дата проведения контроля с 01.02.2024 по 02.02.2024";
    foreach (var (row, width) in new[] { (14, 27), (15, 29), (16, 27) })
        sheet.Cells[row, 1].Value = new string('x', width) + " Synthetic";
    sheet.Cells[18, 3].Value = "Synthetic A";
    sheet.Cells[18, 5].Value = "Synthetic B";
    foreach (var column in new[] { 3, 5 })
        foreach (var row in new[] { 19,20,21,22,24,25,27,28,29,30,32,33,34,35,36,37 })
            sheet.Cells[row, column].Value = 1;
    if (badMetric)
        sheet.Cells[19, 5].Value = "bad metric";
    package.SaveAs(new FileInfo(path));
}
