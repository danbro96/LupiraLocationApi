namespace LupiraLocationApi.Core.Dtos.Location;

/// <summary>A coarse "where was I at T" answer — a place label + coarsened coordinate, never the raw fix. Synergy-safe.</summary>
public sealed class PlaceLabelAtDto
{
    public required DateTimeOffset Ts { get; set; }

    public required string? Label { get; set; }

    public required double Lat { get; set; }

    public required double Lon { get; set; }

    public required string Source { get; set; }

    /// <summary>Time of the matched fix; when Source is visit, the visit's fix nearest to <see cref="Ts"/> (null once raw fixes age out).</summary>
    public required DateTimeOffset? FixTs { get; set; }

    /// <summary>Spread of the covering visit's fixes when Source is visit.</summary>
    public required double? RadiusM { get; set; }

    /// <summary>Longest stretch without fixes inside the covering visit when Source is visit; a long gap means the stay
    /// is inferred across missing data.</summary>
    public required double? MaxGapS { get; set; }
}
