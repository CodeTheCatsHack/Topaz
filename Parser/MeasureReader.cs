using System.Globalization;
using System.Text.RegularExpressions;
using Scaffold.Model;

namespace Parser
{
    /// <summary>Общие правила чтения протокола Topaz для обеих реализаций XLSX.</summary>
    public abstract class MeasureReader
    {
        protected abstract int LastColumn { get; }
        protected abstract object? GetValue(int row, int column);

        private string? Text(int row, int column) =>
            Convert.ToString(GetValue(row, column), CultureInfo.InvariantCulture);

        public MeasureInfo? ParseMeasureInfo(ref Measure measure)
        {
            var company = Text(5, 1)?.Trim();
            if (string.IsNullOrEmpty(company))
                return null;

            return new MeasureInfo
            {
                CompanyName = company,
                CompanyType = Text(6, 1)?.Trim() ?? "",
                CompanyAbbr = Text(7, 1)?.Trim('(', ')') ?? "",
                CompanyFullname = Text(8, 1) ?? "",
                Protocol = Text(10, 1) ?? "",
                Measure = measure
            };
        }

        /// <summary>
        /// Получить информацию о Measure
        /// </summary>
        /// <returns></returns>
        public Measure ParseMeasure()
        {
            Measure measure = new Measure();
            var dateLine = Text(13, 1) ?? "";
            var rawDates = Regex.Split(dateLine.Trim(), @"\s+");
            if (rawDates.Length < 7 ||
                !DateOnly.TryParseExact(rawDates[4], "dd.MM.yyyy", out var startDate) ||
                !DateOnly.TryParseExact(rawDates[6], "dd.MM.yyyy", out var endDate) || endDate < startDate)
                throw new FormatException("Некорректные даты измерения в строке 13.");

            measure.StartMeasure = startDate;
            measure.EndMeasure = endDate;
            measure.Place = ReadHeader(14, 27);
            measure.Conditions = ReadHeader(15, 29);
            measure.Equipment = ReadHeader(16, 27);
            measure.MeasureInfo = ParseMeasureInfo(ref measure)!;

            var lastColumn = LastColumn;
            for (var column = 3; column <= lastColumn; column++)
            {
                var subject = Text(18, column)?.Trim();
                if (string.IsNullOrEmpty(subject))
                {
                    // A real spacer column is allowed; a column containing metrics
                    // without a subject must never disappear from the import.
                    if (MetricRows.Any(row => HasValue(GetValue(row, column))))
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
            var value = Text(row, 1);
            if (value is null || value.Length <= labelLength || string.IsNullOrWhiteSpace(value[labelLength..]))
                throw new FormatException($"Отсутствует описание измерения в строке {row}.");
            return value[labelLength..].Trim();
        }

        private static readonly int[] MetricRows = { 19, 20, 21, 22, 24, 25, 27, 28, 29, 30, 32, 33, 34, 35, 36, 37 };

        private static bool HasValue(object? value) =>
            value is not null && (value is not string text || !string.IsNullOrWhiteSpace(text));

        private T ReadMetric<T>(int row, int column) where T : struct
        {
            // Blank cells retain the template's original zero default.
            var value = GetValue(row, column);
            if (value is null || value is string text && string.IsNullOrWhiteSpace(text))
                return default;

            if (value is not (string or double or float or decimal or int or long))
                throw new FormatException($"В строке {row} ожидается числовой показатель.");

            // Spreadsheet numbers are invariant. Accept a decimal comma in text, never thousands separators.
            double parsed = value is string raw
                ? double.Parse(raw.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture)
                : Convert.ToDouble(value, CultureInfo.InvariantCulture);
            if (!double.IsFinite(parsed) || parsed < 0 || parsed > float.MaxValue)
                throw new FormatException($"В строке {row} ожидается конечное неотрицательное число.");
            if (typeof(T) == typeof(int) && parsed != Math.Truncate(parsed))
                throw new FormatException($"В строке {row} ожидается целое число.");

            var number = (T)Convert.ChangeType(parsed, typeof(T), CultureInfo.InvariantCulture);
            return number;
        }
    }
}
