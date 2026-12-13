namespace LupiraLocationApi.Core.Application.Telemetry;

/// <summary>Names the place at a coordinate. Null when unknown or unavailable; never fails the caller.</summary>
public interface IPlaceLabeler
{
    Task<string?> LabelAsync(double lat, double lon, CancellationToken ct = default);
}
