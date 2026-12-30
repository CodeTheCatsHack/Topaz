using OfficeOpenXml;

namespace Parser
{
    /// <summary>
    /// Чтение файлов Excel через EPPlus
    /// </summary>
    public class Interpreter : MeasureReader, IDisposable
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

        protected override int LastColumn => _ws.Dimension?.End.Column ?? 0;
        protected override object? GetValue(int row, int column) => _ws.GetValue(row, column);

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