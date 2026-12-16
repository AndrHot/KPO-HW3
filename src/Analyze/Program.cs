using System.Net;
using System.Text.Json;

var app = WebApplication.Create(args);
using var store = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
Directory.CreateDirectory("data");

app.MapPost("/reports/{id:guid}", async Task<IResult> (Guid id) =>
{
    var path = $"data/{id}.json";
    if (File.Exists(path) && ReadReport(path) is Report saved)
        return Results.Ok(saved);

    Artifact artifact;
    try
    {
        using var response = await store.GetAsync($"http://store:8080/artifacts/{id}");
        if (response.StatusCode == HttpStatusCode.NotFound)
            return Results.NotFound(new { id, error = "Сдача не найдена." });
        response.EnsureSuccessStatusCode();
        artifact = (await response.Content.ReadFromJsonAsync<Artifact>())!;
    }
    catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
    {
        return Results.Json(new { id, error = "Не удалось получить файл из Store." }, statusCode: 503);
    }

    var (success, details) = BuildCheck.Check(artifact.Name, artifact.Content);
    var report = new Report(id, artifact.Student, artifact.Assignment, artifact.SubmittedAt,
        artifact.Name, success ? "passed" : "failed", success, details);
    var temp = $"data/{Guid.NewGuid()}.tmp";
    try
    {
        await File.WriteAllTextAsync(temp, JsonSerializer.Serialize(report));
        File.Move(temp, path, true);
    }
    finally
    {
        File.Delete(temp);
    }
    return Results.Ok(report);
});

app.MapGet("/reports/{id:guid}", IResult (Guid id) =>
{
    var path = $"data/{id}.json";
    if (!File.Exists(path))
        return Results.NotFound(new { id, error = "Отчёт не найден." });
    var report = ReadReport(path);
    return report != null ? Results.Ok(report)
        : Results.Conflict(new { id, error = "Отчёт повреждён. Повторите проверку по ID." });
});

app.MapGet("/assignments/{assignment}/reports", (string assignment) =>
{
    var reports = new List<Report>();
    var unreadable = 0;
    foreach (var path in Directory.EnumerateFiles("data", "*.json"))
    {
        var report = ReadReport(path);
        if (report == null) unreadable++;
        else if (report.Assignment == assignment) reports.Add(report);
    }
    reports.Sort((a, b) => b.SubmittedAt.CompareTo(a.SubmittedAt));
    var passed = reports.Count(r => r.Success);
    return Results.Ok(new { assignment, total = reports.Count, passed, failed = reports.Count - passed, unreadable, reports });
});

app.Run();

static Report? ReadReport(string path)
{
    try
    {
        var report = JsonSerializer.Deserialize<Report>(File.ReadAllText(path));
        return report != null && report.Id != Guid.Empty && !string.IsNullOrWhiteSpace(report.Assignment)
            ? report : null;
    }
    catch (JsonException)
    {
        return null;
    }
}

record Artifact(string Student, string Assignment, DateTimeOffset SubmittedAt, string Name, byte[] Content);
record Report(Guid Id, string Student, string Assignment, DateTimeOffset SubmittedAt,
    string Name, string Status, bool Success, string Details);
