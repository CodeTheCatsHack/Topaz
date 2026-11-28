using System.Text.RegularExpressions;
using OfficeOpenXml;
using Scaffold.Model;

namespace Parser
{
    /// <summary>
    /// Интерпритатор Microsoft Excel файлов
    /// </summary>
    public class Interpreter : IDisposable
    {
        private readonly ExcelPackage _package;
        public readonly string Filepath;

        /// <summary>
        /// Конструктор класса
        /// </summary>
        /// <param name="filepath">путь до файла</param>
        public Interpreter(string filepath)
        {
            if (!File.Exists(filepath))
            {
                throw new FileNotFoundException("file not found: " + filepath);
            }
            else if (!string.Equals(Path.GetExtension(filepath), ".xlsx", StringComparison.OrdinalIgnoreCase))
            {
                throw new Exceptions.FileWrongExtensionException(Path.GetExtension(filepath), ".xlsx");
            }

            try
            {
                Filepath = filepath;
                ExcelPackage.LicenseContext ??= LicenseContext.NonCommercial;
                _package = new ExcelPackage(filepath);
            }
            catch (Exception ex)
            {
                throw new Exceptions.ConstructorException(ex);
            }
        }

        private ExcelWorksheet _ws => _package.Workbook.Worksheets.FirstOrDefault()
            ?? throw new FormatException("В книге отсутствует рабочий лист.");

        public void Dispose()
        {
            _package.Dispose();
        }

        /// <summary>
        /// Получить информацию о MeasureInfo
        /// </summary>
        /// <param name="measure">родительский элемент</param>
        /// <returns></returns>
        public MeasureInfo? ParseMeasureInfo(ref Measure measure)
        {
            try
            {
                return new MeasureInfo
                {
                    CompanyName = _ws.GetValue<string>(5, 1).Trim(),
                    CompanyType = _ws.GetValue<string>(6, 1).Trim(),
                    CompanyAbbr = _ws.GetValue<string>(7, 1).TrimEnd(')').TrimStart('('),
                    CompanyFullname = _ws.GetValue<string>(8, 1),
                    Protocol = _ws.GetValue<string>(10, 1),
                    Measure = measure
                };
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// Получить информацию о Measure
        /// </summary>
        /// <returns></returns>
        public Measure? ParseMeasure()
        {
            Measure measure = new Measure();
            var dateLine = _ws.GetValue<string>(13, 1) ?? "";
            var rawDates = Regex.Split(dateLine.Trim(), @"\s+");
            if (rawDates.Length < 7 ||
                !DateOnly.TryParseExact(rawDates[4], "dd.MM.yyyy", out var startDate) ||
                !DateOnly.TryParseExact(rawDates[6], "dd.MM.yyyy", out var endDate))
                throw new FormatException("Некорректные даты измерения в строке 13.");

            measure.StartMeasure = startDate;
            measure.EndMeasure = endDate;
            measure.Place = ReadHeader(14, 27);
            measure.Conditions = ReadHeader(15, 29);
            measure.Equipment = ReadHeader(16, 27);
            measure.MeasureInfo = ParseMeasureInfo(ref measure);

            var lastColumn = _ws.Dimension?.End.Column ?? 0;
            for (var column = 3; column <= lastColumn; column++)
            {
                var subject = _ws.GetValue<string>(18, column)?.Trim();
                if (string.IsNullOrEmpty(subject))
                {
                    // A real spacer column is allowed; a column containing metrics
                    // without a subject must never disappear from the import.
                    if (MetricRows.Any(row => HasValue(_ws.GetValue(row, column))))
                        throw new FormatException($"Отсутствует объект измерения в столбце {column}.");
                    continue;
                }

                try
                {
                    measure.MeasureGroups.Add(ParseMeasureGroup(measure, column, subject));
                }
                catch (Exception ex) when (ex is FormatException or InvalidCastException or OverflowException)
                {
                    throw new FormatException($"Некорректные показатели в столбце {column}.", ex);
                }
            }

            if (measure.MeasureGroups.Count == 0)
                throw new FormatException("В книге отсутствуют группы измерений.");

            return measure;
        }

        /// <summary>
        /// Спарсить MeasureGroup относительно колонки
        /// </summary>
        /// <param name="measure">родительский элемент</param>
        /// <param name="column">номер колонки Excel</param>
        /// <param name="subject">название объекта измерения</param>
        /// <returns></returns>
        private MeasureGroup ParseMeasureGroup(Measure measure, int column, string subject)
        {
            var measureGroup = new MeasureGroup
            {
                Measure = measure,
                MeasureSubject = subject,
                VoiceConnectionMetric = new VoiceConnectionMetric()
                {
                    VoiceServiceNonAcessibility = ReadMetric<float>(19, column),
                    VoiceServiceCutOfffRatio = ReadMetric<float>(20, column),
                    SpeechQualityCallBasis = ReadMetric<float>(21, column),
                    NegativeMossamplesRatio = ReadMetric<float>(22, column)
                },
                MessagingMetric = new MessagingMetric()
                {
                    UndeliveredMessagePercentage = ReadMetric<float>(24, column),
                    AverageMessageDeliveryTime = ReadMetric<float>(25, column)
                },
                HttpTransmittingMetric = new HttpTransmittingMetric()
                {
                    SessionFailureRatio = ReadMetric<float>(27, column),
                    UlmeanUserDataRate = ReadMetric<float>(28, column),
                    DlmeanUserDataRate = ReadMetric<float>(29, column),
                    SessionTime = ReadMetric<float>(30, column)
                },
                ReferenceInfoMetric = new ReferenceInfoMetric()
                {
                    TotalTestVoiceConnections = ReadMetric<int>(32, column),
                    TotalVoiceSequences = ReadMetric<int>(33, column),
                    NegativeMossamplesCount = ReadMetric<int>(34, column),
                    TotalMessagesSent = ReadMetric<int>(35, column),
                    TotalConnectionAttempts = ReadMetric<int>(36, column),
                    TotalTestSessions = ReadMetric<int>(37, column)
                }
            };
            measureGroup.VoiceConnectionMetric.MeasureGroup = measureGroup;
            measureGroup.MessagingMetric.MeasureGroup = measureGroup;
            measureGroup.HttpTransmittingMetric.MeasureGroup = measureGroup;
            measureGroup.ReferenceInfoMetric.MeasureGroup = measureGroup;
            return measureGroup;
        }

        private string ReadHeader(int row, int labelLength)
        {
            var value = _ws.GetValue<string>(row, 1);
            if (value is null || value.Length < labelLength)
                throw new FormatException($"Отсутствует описание измерения в строке {row}.");
            return value[labelLength..].Trim();
        }

        private static readonly int[] MetricRows = { 19, 20, 21, 22, 24, 25, 27, 28, 29, 30, 32, 33, 34, 35, 36, 37 };

        private static bool HasValue(object? value) =>
            value is not null && (value is not string text || !string.IsNullOrWhiteSpace(text));

        private T ReadMetric<T>(int row, int column) where T : struct
        {
            // Blank cells retain the template's original zero default.
            var value = _ws.GetValue(row, column);
            if (value is null || value is string text && string.IsNullOrWhiteSpace(text))
                return default;

            if (value is not (string or double or float or decimal or int or long))
                throw new FormatException($"В строке {row} ожидается числовой показатель.");

            var number = (T)Convert.ChangeType(value, typeof(T), System.Globalization.CultureInfo.CurrentCulture);
            if (number is float metric && !float.IsFinite(metric))
                throw new FormatException($"В строке {row} ожидается конечное число.");
            return number;
        }

        /// <summary>
        /// Кастомые ошибки
        /// </summary>
        public static class Exceptions
        {
            /// <summary>
            /// Представляет ошибку неверного расширения файла
            /// </summary>
            public class FileWrongExtensionException : Exception
            {
                public FileWrongExtensionException(string extActual, string extExpected) : base(
                    $"Получен неправильный формат файла: '{extActual}', ожидался: '{extExpected}'")
                {
                }
            }

            /// <summary>
            /// Представляет ошибку конструктора
            /// </summary>
            public class ConstructorException : Exception
            {
                public ConstructorException(Exception? inner) : base(
                    "Ошибка инициализации класса. См. внутреннее исключение", inner)
                {
                }
            }
        }
    }
}