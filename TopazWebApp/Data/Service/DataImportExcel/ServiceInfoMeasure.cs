using System.Collections.ObjectModel;
using Blazorise;
using Parser;
using Scaffold.Model;

namespace Topaz.Data.Service;

public class ServiceInfoMeasure
{
    public ServiceInfoMeasure(IWebHostEnvironment webHostEnvironment)
    {
        HostingEnvironment = webHostEnvironment;
    }

    private IWebHostEnvironment HostingEnvironment { get; }
    public static ObservableCollection<Measure> Measures { get; set; } = new();

    public async Task<int> GetDataMeasures(List<IFileEntry> filesToUpload)
    {
        var rejected = 0;
        foreach (var file in filesToUpload)
        {
            if (!string.Equals(Path.GetExtension(file.Name), ".xlsx", StringComparison.OrdinalIgnoreCase))
            {
                rejected++;
                continue;
            }

            var id = Guid.NewGuid();
            var path = Path.Combine(HostingEnvironment.WebRootPath, "file", $"{id}.xlsx");
            var imported = false;
            try
            {
                await using (var output = new FileStream(path, FileMode.CreateNew))
                await using (var input = file.OpenReadStream())
                    await input.CopyToAsync(output);

                using var interpreter = new Interpreter(path);
                var measure = interpreter.ParseMeasure();
                if (measure is null)
                    throw new FormatException("Не удалось прочитать данные измерения.");

                measure.FileGuid = id;
                Measures.Add(measure);
                imported = true;
            }
            catch (Exception error) when (IsInvalidWorkbook(error))
            {
                rejected++;
            }
            finally
            {
                if (!imported) File.Delete(path);
            }
        }
        return rejected;
    }

    internal static bool IsInvalidWorkbook(Exception error) =>
        error is FormatException or InvalidDataException or Interpreter.Exceptions.ConstructorException;
}
