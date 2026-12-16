var app = WebApplication.Create(args);
Directory.CreateDirectory("data");

app.MapPost("/artifacts", async (Artifact artifact) =>
{
    var path = $"data/{artifact.Id}.json";
    var temp = $"data/{Guid.NewGuid()}.tmp";
    try
    {
        await File.WriteAllTextAsync(temp, System.Text.Json.JsonSerializer.Serialize(artifact));
        File.Move(temp, path);
        return Results.Ok(artifact.Id);
    }
    finally
    {
        File.Delete(temp);
    }
});

app.MapGet("/artifacts/{id:guid}", IResult (Guid id) =>
{
    var path = Path.GetFullPath($"data/{id}.json");
    return File.Exists(path) ? Results.File(path, "application/json") : Results.NotFound();
});

app.Run();

record Artifact(Guid Id, string Student, string Assignment, DateTimeOffset SubmittedAt, string Name, byte[] Content);
