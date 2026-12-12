using System.Text.RegularExpressions;

namespace Rail.Maui;

internal static partial class StationLinks
{
    internal const string Host = "railapi.kofi.rest";
    internal const string Prefix = "/open/stations/";
    private static string? pendingPath;

    internal static event Action? Received;

    internal static bool Receive(string? address)
    {
        if (GetStationPath(address) is not { } path) return false;
        Interlocked.Exchange(ref pendingPath, path);
        Received?.Invoke();
        return true;
    }

    internal static string? TakePendingPath() => Interlocked.Exchange(ref pendingPath, null);

    internal static string? GetStationPath(string? address)
    {
        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps ||
            uri.Host != Host || !uri.IsDefaultPort || uri.UserInfo.Length != 0 || uri.Fragment.Length != 0 ||
            !uri.AbsolutePath.StartsWith(Prefix, StringComparison.Ordinal))
            return null;

        var stationId = uri.AbsolutePath[Prefix.Length..];
        if (!StationIdPattern().IsMatch(stationId)) return null;

        const string lineQuery = "?lineId=";
        if (uri.Query.Length != 0 && (!uri.Query.StartsWith(lineQuery, StringComparison.Ordinal) ||
            !byte.TryParse(uri.Query.AsSpan(lineQuery.Length), System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out var lineId) || lineId == 0))
            return null;

        return $"/stations/{stationId}{uri.Query}";
    }

    [GeneratedRegex(@"\A[A-Za-z0-9_-]{1,64}\z")]
    private static partial Regex StationIdPattern();
}
