using ComfyStudio;

var baseUrl = args.ElementAtOrDefault(0)
    ?? Environment.GetEnvironmentVariable("COMFYUI_API_URL")
    ?? "https://comfyui.ol1n.com";
var cfId = Environment.GetEnvironmentVariable("CF_ACCESS_CLIENT_ID") ?? "";
var cfSecret = Environment.GetEnvironmentVariable("CF_ACCESS_CLIENT_SECRET") ?? "";

var client = new ComfyClient(baseUrl, cfId, cfSecret);
var session = Session.Create();

Console.ForegroundColor = ConsoleColor.Cyan;
Console.WriteLine("=== ComfyStudio ===");
Console.ResetColor();
Console.WriteLine($"Server : {baseUrl}");
Console.WriteLine($"Output : {Path.GetFullPath(session.OutputDir)}");
Console.WriteLine();

Console.Write("Prompt: ");
var prompt = Console.ReadLine()?.Trim() ?? "";
if (string.IsNullOrEmpty(prompt))
{
    Console.Error.WriteLine("No prompt, exiting.");
    return;
}

while (true)
{
    Console.WriteLine();
    Console.ForegroundColor = ConsoleColor.Yellow;
    Console.WriteLine($"[Round {session.Round}] \"{prompt}\"");
    Console.ResetColor();

    List<byte[]> images;
    try
    {
        images = await client.GenerateAsync(prompt, batchSize: 4);
    }
    catch (Exception ex)
    {
        Console.ForegroundColor = ConsoleColor.Red;
        Console.Error.WriteLine($"Error: {ex.Message}");
        Console.ResetColor();
        break;
    }

    var paths = session.SaveRound(prompt, images);
    Console.WriteLine("Saved:");
    for (int i = 0; i < paths.Count; i++)
        Console.WriteLine($"  [{i + 1}] {paths[i]}");

    // Open folder in Finder
    try { System.Diagnostics.Process.Start("open", Path.GetDirectoryName(paths[0])!); }
    catch { /* non-macOS */ }

    Console.WriteLine();
    Console.Write("Select variant [1-4] (Enter = quit): ");
    var sel = Console.ReadLine()?.Trim();
    if (string.IsNullOrEmpty(sel)) break;

    if (!int.TryParse(sel, out var choice) || choice < 1 || choice > images.Count)
    {
        Console.WriteLine("Invalid choice, try again.");
        session.NextRound();
        continue;
    }
    session.SetSelected(choice - 1);

    Console.Write("Add to prompt (Enter = keep same): ");
    var extra = Console.ReadLine()?.Trim();
    if (!string.IsNullOrEmpty(extra))
        prompt = prompt + ", " + extra;

    session.NextRound();
}

Console.WriteLine();
Console.ForegroundColor = ConsoleColor.Green;
Console.WriteLine($"Session saved: {Path.GetFullPath(session.OutputDir)}/session.json");
Console.ResetColor();
