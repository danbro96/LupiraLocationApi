namespace LupiraLocationApi.Core.Dtos.Devices;

/// <summary>Result of registering a device. <see cref="ApiKey"/> is the one-time plaintext ingest credential
/// (<c>{keyId:N}.{secret}</c>) — it is shown only here and never retrievable again; only its hash is stored. A registration
/// carrying the <c>ExternalId</c> of the caller's active device returns that device with a fresh key (its old keys are
/// revoked), and new fixes must continue above <see cref="LastSeq"/>.</summary>
public sealed class RegisterDeviceResponse
{
    public required DeviceDto Device { get; set; }

    public required Guid KeyId { get; set; }

    public required string ApiKey { get; set; }

    public long? LastSeq { get; set; }
}
