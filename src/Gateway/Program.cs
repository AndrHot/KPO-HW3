var app = WebApplication.Create(args);
using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };

app.MapPost("/submissions", async Task<IResult> (HttpRequest request) =>
{
    if (!request.HasFormContentType)
        return Results.BadRequest("Ожидается multipart/form-data.");

    IFormCollection form;
    try
    {
        form = await request.ReadFormAsync();
    }
    catch (BadHttpRequestException e)
    {
        return Results.Json(new { error = "Проверьте размер и формат запроса." }, statusCode: e.StatusCode);
    }
    catch (Exception e) when (e is InvalidDataException or IOException)
    {
        return Results.BadRequest("Не удалось прочитать форму. Проверьте multipart/form-data.");
    }
    if (form["student"].Count != 1 || form["assignment"].Count != 1)
        return Results.BadRequest("Укажите одного студента и одно задание.");
    var student = form["student"].ToString().Trim();
    var assignment = form["assignment"].ToString().Trim();
    var file = form.Files.GetFile("file");
    if (student.Length == 0 || assignment.Length == 0 || file == null || form.Files.Count != 1)
        return Results.BadRequest("Укажите student, assignment и один файл в поле file.");
    if (student.Length > 150 || !ValidAssignment(assignment))
        return Results.BadRequest("Имя до 150 символов, задание до 80. В задании допустимы буквы, цифры, - и _.");
    if (file.Length > 5 * 1024 * 1024)
        return Results.Json(new { error = "Максимальный размер файла — 5 МБ." }, statusCode: 413);

    var content = new byte[(int)file.Length];
    await using (var stream = file.OpenReadStream())
        await stream.ReadExactlyAsync(content);
    var id = Guid.NewGuid();
    var artifact = new
    {
        id, student, assignment, submittedAt = DateTimeOffset.UtcNow,
        name = Path.GetFileName(file.FileName), content
    };

    try
    {
        using var response = await client.PostAsJsonAsync("http://store:8080/artifacts", artifact);
        response.EnsureSuccessStatusCode();
    }
    catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
    {
        return Results.Json(new
        {
            id,
            error = "Store не подтвердил запись. Повторите проверку по ID. Если сдача не найдена, загрузите файл заново."
        }, statusCode: 503);
    }
    return await Analyze(HttpMethod.Post, $"reports/{id}", id);
});

app.MapPost("/submissions/{id:guid}/retry", (Guid id) => Analyze(HttpMethod.Post, $"reports/{id}", id));
app.MapGet("/reports/{id:guid}", (Guid id) => Analyze(HttpMethod.Get, $"reports/{id}"));
app.MapGet("/assignments/{assignment}/reports", async Task<IResult> (string assignment) =>
{
    if (!ValidAssignment(assignment))
        return Results.BadRequest("Некорректный ID задания.");
    return await Analyze(HttpMethod.Get, $"assignments/{Uri.EscapeDataString(assignment)}/reports");
});

app.Run();

static bool ValidAssignment(string value) => value.Length is > 0 and <= 80 &&
    value.All(c => char.IsLetterOrDigit(c) || c == '-' || c == '_');

async Task<IResult> Analyze(HttpMethod method, string path, Guid? id = null)
{
    try
    {
        using var request = new HttpRequestMessage(method, $"http://analyze:8080/{path}");
        using var response = await client.SendAsync(request);
        if ((int)response.StatusCode >= 500 && (int)response.StatusCode != 503)
            return Results.Json(new { id, error = "Analyze не смог обработать запрос." }, statusCode: 502);
        return Results.Content(await response.Content.ReadAsStringAsync(), "application/json",
            statusCode: (int)response.StatusCode);
    }
    catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
    {
        return Results.Json(new { id, error = "Analyze недоступен. Повторите запрос позже." }, statusCode: 503);
    }
}
