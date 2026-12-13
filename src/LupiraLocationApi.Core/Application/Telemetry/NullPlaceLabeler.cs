namespace LupiraLocationApi.Core.Application.Telemetry;

/// <summary>Used when no place source is configured: every label is null.</summary>
public sealed class NullPlaceLabeler : IPlaceLabeler
{
    public Task<string?> LabelAsync(double lat, double lon, CancellationToken ct = default) => Task.FromResult<string?>(null);
}
