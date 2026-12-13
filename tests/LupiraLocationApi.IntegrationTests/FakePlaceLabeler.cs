using System.Globalization;
using LupiraLocationApi.Core.Application.Telemetry;

namespace LupiraLocationApi.IntegrationTests;

/// <summary>Labels a coordinate with its own 5-decimal text, so a test can tell the raw coordinate from the quantized one.</summary>
public sealed class FakePlaceLabeler : IPlaceLabeler
{
    public static string LabelFor(double lat, double lon) => string.Create(CultureInfo.InvariantCulture, $"Place {lat:F5} {lon:F5}");

    public Task<string?> LabelAsync(double lat, double lon, CancellationToken ct = default) => Task.FromResult<string?>(LabelFor(lat, lon));
}
