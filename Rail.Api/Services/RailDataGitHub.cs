using System.IO.Compression;
using System.Text.Json;

namespace Rail.Api.Services;

public sealed class RailDataGitHub(HttpClient client)
{
    private const string Repository = "Pargar-Studio/RailData";
    private const int MaxDownloadBytes = 16 * 1024 * 1024;
    private const int MaxJsonBytes = 32 * 1024 * 1024;

    internal async Task<RailDataSnapshot> ReadAsync(CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        try
        {
            using var revision = await ReadJsonAsync($"https://api.github.com/repos/{Repository}/commits/master", timeout.Token);
            var commit = revision.RootElement.GetProperty("sha").GetString();
            if (commit is null || commit.Length != 40 || !commit.All(Uri.IsHexDigit))
                throw new InvalidDataException("GitHub returned an invalid commit identifier.");

            using var downloaded = await DownloadAsync($"https://codeload.github.com/{Repository}/zip/{commit}", timeout.Token);
            using var archive = new ZipArchive(downloaded, ZipArchiveMode.Read);
            var snapshot = new RailDataSnapshot(Repository, commit);
            try
            {
                long total = 0;
                foreach (var entry in archive.Entries)
                {
                    var parts = entry.FullName.Split('/');
                    if (parts.Length != 2 || !parts[1].EndsWith(".json", StringComparison.OrdinalIgnoreCase)) continue;

                    total += entry.Length;
                    if (total > MaxJsonBytes) throw new InvalidDataException("RailData is too large.");
                    var name = Path.GetFileNameWithoutExtension(parts[1]);
                    if (snapshot.Files.ContainsKey(name)) throw new InvalidDataException("RailData contains duplicate table files.");
                    try
                    {
                        using var content = entry.Open();
                        using var reader = new StreamReader(content);
                        using var json = JsonDocument.Parse(await reader.ReadToEndAsync(timeout.Token));
                        snapshot.Files.Add(name, new RailDataFile(json.RootElement.Clone(), null));
                    }
                    catch (JsonException exception)
                    {
                        snapshot.Files.Add(name, new RailDataFile(default, $"Invalid JSON at line {exception.LineNumber + 1}."));
                    }
                }
                return snapshot;
            }
            catch (ArgumentException exception)
            {
                throw new InvalidDataException("RailData contains invalid file names.", exception);
            }
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or InvalidDataException or JsonException
            or KeyNotFoundException or InvalidOperationException
            || exception is OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            throw new RailDataSourceException(exception);
        }
    }

    private async Task<JsonDocument> ReadJsonAsync(string url, CancellationToken cancellationToken)
    {
        using var content = await DownloadAsync(url, cancellationToken);
        return await JsonDocument.ParseAsync(content, cancellationToken: cancellationToken);
    }

    private async Task<MemoryStream> DownloadAsync(string url, CancellationToken cancellationToken)
    {
        using var response = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength > MaxDownloadBytes)
            throw new InvalidDataException("GitHub response is too large.");

        using var input = await response.Content.ReadAsStreamAsync(cancellationToken);
        var output = new MemoryStream();
        try
        {
            var buffer = new byte[81920];
            int length;
            while ((length = await input.ReadAsync(buffer, cancellationToken)) != 0)
            {
                if (output.Length + length > MaxDownloadBytes)
                    throw new InvalidDataException("GitHub response is too large.");
                output.Write(buffer, 0, length);
            }
            output.Position = 0;
            return output;
        }
        catch
        {
            output.Dispose();
            throw;
        }
    }
}

internal sealed record RailDataSnapshot(string Repository, string Commit)
{
    public Dictionary<string, RailDataFile> Files { get; } = new(StringComparer.OrdinalIgnoreCase);
}

internal sealed record RailDataFile(JsonElement Rows, string? Error);

public sealed class RailDataSourceException(Exception inner) : Exception("Could not read the RailData snapshot.", inner);
