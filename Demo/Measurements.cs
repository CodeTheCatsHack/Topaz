using Microsoft.Data.Sqlite;
using Scaffold.Model;

namespace Topaz.Demo;

internal record Site(string Name, double Download, double Upload, double Failures, double Mos, double Sms, int Calls);

// One connection per interactive Blazor circuit. Closing it destroys the private database.
internal sealed class Measurements : IDisposable
{
    private readonly SqliteConnection db = new("Data Source=:memory:;Pooling=False");
    public string? Caption { get; private set; }

    public Measurements()
    {
        db.Open();
        using var create = db.CreateCommand();
        create.CommandText = """
            CREATE TABLE sites(name TEXT NOT NULL, dl REAL, ul REAL, failures REAL, mos REAL, sms REAL, calls INTEGER)
            """;
        create.ExecuteNonQuery();
    }

    public void Replace(Measure measure)
    {
        using var tx = db.BeginTransaction();
        using var cmd = db.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "DELETE FROM sites";
        cmd.ExecuteNonQuery();
        cmd.CommandText = "INSERT INTO sites VALUES ($name, $dl, $ul, $failures, $mos, $sms, $calls)";
        foreach (var group in measure.MeasureGroups)
        {
            var http = group.HttpTransmittingMetric;
            var voice = group.VoiceConnectionMetric;
            cmd.Parameters.Clear();
            cmd.Parameters.AddWithValue("$name", group.MeasureSubject);
            cmd.Parameters.AddWithValue("$dl", http.DlmeanUserDataRate / 1000d);
            cmd.Parameters.AddWithValue("$ul", http.UlmeanUserDataRate / 1000d);
            cmd.Parameters.AddWithValue("$failures", voice.VoiceServiceNonAcessibility);
            cmd.Parameters.AddWithValue("$mos", voice.SpeechQualityCallBasis);
            cmd.Parameters.AddWithValue("$sms", group.MessagingMetric.UndeliveredMessagePercentage);
            cmd.Parameters.AddWithValue("$calls", group.ReferenceInfoMetric.TotalTestVoiceConnections);
            cmd.ExecuteNonQuery();
        }
        tx.Commit();
        Caption = $"{measure.Place} · {measure.StartMeasure:dd.MM.yyyy} — {measure.EndMeasure:dd.MM.yyyy}";
    }

    public List<Site> Read()
    {
        using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT name, dl, ul, failures, mos, sms, calls FROM sites ORDER BY dl DESC, rowid";
        using var rows = cmd.ExecuteReader();
        var result = new List<Site>();
        while (rows.Read())
            result.Add(new Site(rows.GetString(0), rows.GetDouble(1), rows.GetDouble(2),
                rows.GetDouble(3), rows.GetDouble(4), rows.GetDouble(5), rows.GetInt32(6)));
        return result;
    }

    public void Dispose() => db.Dispose();
}
