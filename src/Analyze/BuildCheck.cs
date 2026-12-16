using System.IO.Compression;
using System.Text;

static class BuildCheck
{
    public static (bool Success, string Details) Check(string name, byte[] content)
    {
        if (content.Length == 0)
            return (false, "Файл пуст.");
        if (name.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
            return string.IsNullOrWhiteSpace(Encoding.UTF8.GetString(content).TrimStart('\uFEFF'))
                ? (false, "В исходнике только пробельные символы.")
                : (true, "Получен непустой файл C#.");
        if (!name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            return (false, "Поддерживаются .cs и .zip.");

        try
        {
            using var archive = new ZipArchive(new MemoryStream(content));
            var projects = new HashSet<string>(StringComparer.Ordinal);
            var sources = new List<string>();
            foreach (var entry in archive.Entries)
            {
                var path = entry.FullName.Replace('\\', '/');
                if (entry.Length == 0 || IsBuildOutput(path)) continue;
                var directory = Path.GetDirectoryName(path) ?? "";
                if (path.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase))
                    projects.Add(directory);
                if (path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
                    sources.Add(directory);
            }
            if (projects.Count == 0)
                return (false, "В архиве нет непустого .csproj.");
            if (sources.Count == 0)
                return (false, "В архиве нет исходников C#.");
            foreach (var source in sources)
            {
                for (string? folder = source; folder != null; folder = Path.GetDirectoryName(folder))
                    if (projects.Contains(folder))
                        return (true, "В папке проекта найдены исходники C#.");
            }
            return (false, "Исходники лежат вне папок проектов.");
        }
        catch (InvalidDataException)
        {
            return (false, "Не удалось прочитать ZIP.");
        }
    }

    private static bool IsBuildOutput(string path) =>
        path.Split('/').Any(part => part.Equals("obj", StringComparison.OrdinalIgnoreCase)
            || part.Equals("bin", StringComparison.OrdinalIgnoreCase) || part == "..");
}
