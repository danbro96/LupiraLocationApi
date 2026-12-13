using System.Globalization;
using System.Text.Json;
using LupiraLocationApi.Core.Application.Telemetry;

namespace LupiraLocationApi.Clients;

/// <summary>GeoApi <c>GET /geocode/reverse</c>: a verified gazetteer place name, else the address. Failures return null —
/// a label is decoration, never a reason to fail a rollup or a place-at answer.</summary>
public sealed class GeoPlaceLabelClient(HttpClient http, ILogger<GeoPlaceLabelClient> logger) : IPlaceLabeler
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<string?> LabelAsync(double lat, double lon, CancellationToken ct = default)
    {
        try
        {
            var qlat = lat.ToString(CultureInfo.InvariantCulture);
            var qlon = lon.ToString(CultureInfo.InvariantCulture);
            using var resp = await http.GetAsync($"geocode/reverse?lat={qlat}&lon={qlon}", ct);
            if (!resp.IsSuccessStatusCode)
            {
                if (resp.StatusCode != System.Net.HttpStatusCode.NotFound)
                    logger.LogWarning("Geo reverse returned {Status} for ({Lat}, {Lon}).", (int) resp.StatusCode, lat, lon);
                return null;
            }

            var body = await resp.Content.ReadFromJsonAsync<ReverseResponse>(Json, ct);
            return body?.PlaceName ?? body?.DisplayName;
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Geo reverse failed for ({Lat}, {Lon}).", lat, lon);
            return null;
        }
    }

    private sealed class ReverseResponse
    {
        public string? PlaceName { get; set; }

        public string? DisplayName { get; set; }
    }
}
