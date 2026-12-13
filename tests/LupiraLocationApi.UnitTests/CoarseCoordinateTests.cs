using LupiraLocationApi.Core.Domain.Telemetry;
using Xunit;

namespace LupiraLocationApi.UnitTests;

public class CoarseCoordinateTests
{
    [Fact]
    public void Quantize_snaps_nearby_coords_to_the_same_cell()
    {
        Assert.Equal(CoarseCoordinate.Quantize(59.32510, 18.07110), CoarseCoordinate.Quantize(59.32499, 18.07051));
        Assert.NotEqual(CoarseCoordinate.Quantize(59.325, 18.071), CoarseCoordinate.Quantize(59.345, 18.071));
    }
}
