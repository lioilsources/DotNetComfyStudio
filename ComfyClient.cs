using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ComfyStudio;

public class ComfyClient
{
    private readonly HttpClient _http;
    private readonly string _base;
    private readonly string _workflowJson;

    public ComfyClient(string baseUrl, string cfId, string cfSecret)
    {
        _base = baseUrl.TrimEnd('/');
        _http = new HttpClient { Timeout = TimeSpan.FromMinutes(2) };
        if (!string.IsNullOrEmpty(cfId))
            _http.DefaultRequestHeaders.Add("CF-Access-Client-Id", cfId);
        if (!string.IsNullOrEmpty(cfSecret))
            _http.DefaultRequestHeaders.Add("CF-Access-Client-Secret", cfSecret);

        _workflowJson = LoadEmbeddedWorkflow();
    }

    public async Task<List<byte[]>> GenerateAsync(string prompt, int batchSize = 4, CancellationToken ct = default)
    {
        var graph = BuildWorkflow(prompt, batchSize);
        var promptId = await SubmitAsync(graph, ct);

        var shortId = promptId.Length > 8 ? promptId[..8] : promptId;
        Console.Write($"  [comfyui] job {shortId}: running");

        var refs = await PollAsync(promptId, ct);
        Console.WriteLine(" done");

        return [.. await Task.WhenAll(refs.Select(r => DownloadAsync(r, ct)))];
    }

    private JsonObject BuildWorkflow(string prompt, int batchSize)
    {
        // Parse fresh each call so we don't mutate shared state
        var graph = JsonNode.Parse(_workflowJson)!.AsObject();
        // CLIPTextEncodeFlux (node 4) uses clip_l + t5xxl, not "text"
        graph["4"]!["inputs"]!["clip_l"] = prompt;
        graph["4"]!["inputs"]!["t5xxl"] = prompt;
        // EmptySD3LatentImage (node 5)
        graph["5"]!["inputs"]!["batch_size"] = batchSize;
        // KSampler (node 6)
        graph["6"]!["inputs"]!["seed"] = RandomSeed();
        return graph;
    }

    private async Task<string> SubmitAsync(JsonObject graph, CancellationToken ct)
    {
        var payload = new JsonObject
        {
            ["prompt"] = graph,
            ["client_id"] = Guid.NewGuid().ToString("N")
        };
        var content = new StringContent(payload.ToJsonString(), Encoding.UTF8, "application/json");
        var resp = await _http.PostAsync(_base + "/prompt", content, ct);
        var body = await resp.Content.ReadAsStringAsync(ct);
        if (!resp.IsSuccessStatusCode)
            throw new Exception($"ComfyUI submit failed ({resp.StatusCode}): {body}");
        var doc = JsonDocument.Parse(body);
        return doc.RootElement.GetProperty("prompt_id").GetString()
            ?? throw new Exception("ComfyUI returned empty prompt_id");
    }

    private async Task<List<ImageRef>> PollAsync(string promptId, CancellationToken ct)
    {
        var deadline = DateTime.UtcNow.AddMinutes(15);
        var url = _base + "/history/" + promptId;

        while (DateTime.UtcNow < deadline)
        {
            await Task.Delay(2000, ct);

            HttpResponseMessage resp;
            try { resp = await _http.GetAsync(url, ct); }
            catch { continue; }
            if (!resp.IsSuccessStatusCode) continue;

            var body = await resp.Content.ReadAsStringAsync(ct);
            var doc = JsonDocument.Parse(body);
            if (!doc.RootElement.TryGetProperty(promptId, out var entry)) continue;

            var status = entry.GetProperty("status");
            if (status.GetProperty("status_str").GetString() == "error")
                throw new Exception($"ComfyUI job {promptId} failed");
            if (!status.GetProperty("completed").GetBoolean()) { Console.Write("."); continue; }

            return CollectImages(entry);
        }
        throw new Exception($"ComfyUI job {promptId} timed out");
    }

    private static List<ImageRef> CollectImages(JsonElement entry)
    {
        var images = new List<ImageRef>();
        if (!entry.TryGetProperty("outputs", out var outputs)) return images;
        foreach (var node in outputs.EnumerateObject().OrderBy(n => n.Name))
        {
            if (!node.Value.TryGetProperty("images", out var imgs)) continue;
            foreach (var img in imgs.EnumerateArray())
            {
                var type = img.TryGetProperty("type", out var t) ? t.GetString() ?? "output" : "output";
                if (type != "output") continue;
                images.Add(new ImageRef(
                    img.GetProperty("filename").GetString()!,
                    img.TryGetProperty("subfolder", out var sf) ? sf.GetString() ?? "" : "",
                    type
                ));
            }
        }
        return images;
    }

    private async Task<byte[]> DownloadAsync(ImageRef img, CancellationToken ct)
    {
        var q = $"?filename={Uri.EscapeDataString(img.Filename)}&subfolder={Uri.EscapeDataString(img.Subfolder)}&type={img.Type}";
        var resp = await _http.GetAsync(_base + "/view" + q, ct);
        if (!resp.IsSuccessStatusCode)
            throw new Exception($"Image download failed ({resp.StatusCode}): {img.Filename}");
        return await resp.Content.ReadAsByteArrayAsync(ct);
    }

    private static string LoadEmbeddedWorkflow()
    {
        var asm = Assembly.GetExecutingAssembly();
        var name = asm.GetManifestResourceNames().First(n => n.EndsWith("flux_dev.json"));
        using var stream = asm.GetManifestResourceStream(name)!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private static long RandomSeed()
    {
        var bytes = new byte[8];
        RandomNumberGenerator.Fill(bytes);
        return Math.Abs(BitConverter.ToInt64(bytes));
    }
}

record ImageRef(string Filename, string Subfolder, string Type);
