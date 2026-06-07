using System.Text.Json;
using System.Text.Json.Nodes;

namespace ComfyStudio;

public class Session
{
    public string OutputDir { get; }
    public int Round { get; private set; } = 1;

    private readonly List<RoundRecord> _rounds = [];

    private Session(string dir) { OutputDir = dir; }

    public static Session Create()
    {
        var dir = Path.Combine("output", DateTime.Now.ToString("yyyyMMdd_HHmmss"));
        Directory.CreateDirectory(dir);
        return new Session(dir);
    }

    public List<string> SaveRound(string prompt, List<byte[]> images)
    {
        var roundDir = Path.Combine(OutputDir, $"round_{Round:D3}");
        Directory.CreateDirectory(roundDir);

        var paths = new List<string>();
        for (int i = 0; i < images.Count; i++)
        {
            var path = Path.Combine(roundDir, $"variant_{i + 1}.png");
            File.WriteAllBytes(path, images[i]);
            paths.Add(path);
        }

        _rounds.Add(new RoundRecord(Round, prompt, paths, null));
        SaveLog();
        return paths;
    }

    public void SetSelected(int zeroBasedIndex)
    {
        if (_rounds.Count == 0) return;
        var last = _rounds[^1];
        _rounds[^1] = last with { Selected = zeroBasedIndex + 1 };
        SaveLog();
    }

    public void NextRound() => Round++;

    private static readonly JsonSerializerOptions s_pretty = new() { WriteIndented = true };

    private void SaveLog()
    {
        var arr = new JsonArray();
        foreach (var r in _rounds)
        {
            var variants = new JsonArray();
            foreach (var p in r.Paths) variants.Add(p);

            var obj = new JsonObject
            {
                ["round"] = r.Round,
                ["prompt"] = r.Prompt,
                ["variants"] = variants,
            };
            if (r.Selected.HasValue) obj["selected"] = r.Selected.Value;
            arr.Add(obj);
        }
        File.WriteAllText(
            Path.Combine(OutputDir, "session.json"),
            arr.ToJsonString(s_pretty)
        );
    }

    private record RoundRecord(int Round, string Prompt, List<string> Paths, int? Selected);
}
