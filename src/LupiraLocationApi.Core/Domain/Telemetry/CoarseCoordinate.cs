namespace LupiraLocationApi.Core.Domain.Telemetry;

/// <summary>The coarsened coordinate surfaced instead of a raw fix.</summary>
public static class CoarseCoordinate
{
    /// <summary>~100 m grid quantization (≈0.001° lat).</summary>
    public static (double Lat, double Lon) Quantize(double lat, double lon) =>
        (Math.Round(lat, 3), Math.Round(lon, 3));
}
