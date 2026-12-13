namespace LupiraLocationApi.Core.Dtos.Devices;

/// <summary>Record the device's own stable id, so a later registration with it re-keys this device.</summary>
public sealed class SetDeviceExternalIdRequest
{
    public required string ExternalId { get; set; }
}
