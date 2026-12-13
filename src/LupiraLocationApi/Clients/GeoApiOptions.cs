using Lupira.Clients.ServiceTokens;

namespace LupiraLocationApi.Clients;

/// <summary>Binds <c>Geo</c> — the location → LupiraGeoApi hop for place labels. Unset <see cref="OutboundHopOptions.BaseUrl"/>
/// ⇒ labels are null.</summary>
public sealed class GeoApiOptions : OutboundHopOptions
{
    public const string SectionName = "Geo";
}
