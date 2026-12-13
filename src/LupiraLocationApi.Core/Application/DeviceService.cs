using Lupira.Auth.DeviceKeys;
using Lupira.Results;
using LupiraLocationApi.Core.Application.Telemetry;
using LupiraLocationApi.Core.Domain;
using LupiraLocationApi.Core.Dtos.Devices;
using LupiraLocationApi.Core.Mappers;
using Marten;

namespace LupiraLocationApi.Core.Application;

/// <summary>Registers and manages a principal's location-tracking devices (plain-doc CRUD). Registration mints a
/// per-device ingest API key (the plaintext is returned once), re-keying the caller's active device with the same external
/// id; retiring a device revokes its keys. Every device is
/// owned directly by the principal that registered it — phase 1 has no sharing, so ownership is the only gate.</summary>
public sealed class DeviceService(IDocumentSession session, LocationIngestService ingest)
{
    public async Task<OpResult<List<DeviceDto>>> ListAsync(Guid principalId, CancellationToken ct = default)
    {
        var devices = await session.Query<Device>().Where(d => d.PrincipalId == principalId).ToListAsync(ct);
        return OpResult<List<DeviceDto>>.Ok(devices.Select(d => d.ToResponse()).ToList());
    }

    public async Task<OpResult<RegisterDeviceResponse>> RegisterAsync(Guid principalId, RegisterDeviceRequest r, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(r.Label)) return OpResult<RegisterDeviceResponse>.Invalid("Label is required.");

        var externalId = string.IsNullOrWhiteSpace(r.ExternalId) ? null : r.ExternalId.Trim();
        var device = externalId is null ? null : await session.Query<Device>()
            .FirstOrDefaultAsync(d => d.PrincipalId == principalId && d.ExternalId == externalId && d.RetiredAt == null, ct);
        var rekeyed = device is not null;
        if (device is null)
        {
            device = new Device
            {
                Id = Guid.NewGuid(),
                PrincipalId = principalId,
                Kind = r.Kind,
                Label = r.Label.Trim(),
                ExternalId = externalId,
                RegisteredAt = DateTimeOffset.UtcNow,
            };
            session.Store(device);
        }
        else
        {
            await RevokeActiveKeysAsync(device.Id, ct);
        }

        var (keyId, secret, hash) = DeviceKeyHashing.Mint();
        session.Store(new DeviceApiKey
        {
            Id = keyId,
            PrincipalId = principalId,
            DeviceId = device.Id,
            KeyHash = hash,
            Scopes = ["ingest"],
            CreatedAt = DateTimeOffset.UtcNow,
        });
        await session.SaveChangesAsync(ct);

        var lastSeq = rekeyed ? (await ingest.GetCursorAsync(principalId, device.Id, ct)).Value!.LastSeq : null;
        return OpResult<RegisterDeviceResponse>.Ok(new RegisterDeviceResponse
        {
            Device = device.ToResponse(),
            KeyId = keyId,
            ApiKey = DeviceKeyHashing.Format(keyId, secret),
            LastSeq = lastSeq,
        });
    }

    public async Task<OpResult<DeviceDto>> RenameAsync(Guid principalId, Guid deviceId, RenameDeviceRequest r, CancellationToken ct = default)
    {
        var device = await session.LoadAsync<Device>(deviceId, ct);
        if (device is null || device.PrincipalId != principalId) return OpResult<DeviceDto>.NotFound();
        if (string.IsNullOrWhiteSpace(r.Label)) return OpResult<DeviceDto>.Invalid("Label is required.");
        device.Label = r.Label.Trim();
        session.Store(device);
        await session.SaveChangesAsync(ct);
        return OpResult<DeviceDto>.Ok(device.ToResponse());
    }

    public async Task<OpResult> RetireAsync(Guid principalId, Guid deviceId, CancellationToken ct = default)
    {
        var device = await session.LoadAsync<Device>(deviceId, ct);
        if (device is null || device.PrincipalId != principalId || device.RetiredAt is not null) return OpResult.NotFound();
        device.RetiredAt = DateTimeOffset.UtcNow;
        session.Store(device);
        await RevokeActiveKeysAsync(deviceId, ct);
        await session.SaveChangesAsync(ct);
        return OpResult.Ok();
    }

    public async Task<OpResult<DeviceDto>> SetExternalIdAsync(Guid principalId, Guid deviceId, SetDeviceExternalIdRequest r, CancellationToken ct = default)
    {
        var device = await session.LoadAsync<Device>(deviceId, ct);
        if (device is null || device.PrincipalId != principalId || device.RetiredAt is not null) return OpResult<DeviceDto>.NotFound();
        if (string.IsNullOrWhiteSpace(r.ExternalId)) return OpResult<DeviceDto>.Invalid("External id is required.");

        var externalId = r.ExternalId.Trim();
        var taken = await session.Query<Device>()
            .AnyAsync(d => d.PrincipalId == principalId && d.ExternalId == externalId && d.RetiredAt == null && d.Id != deviceId, ct);
        if (taken) return OpResult<DeviceDto>.Conflict("Another active device already has this external id.");

        device.ExternalId = externalId;
        session.Store(device);
        await session.SaveChangesAsync(ct);
        return OpResult<DeviceDto>.Ok(device.ToResponse());
    }

    private async Task RevokeActiveKeysAsync(Guid deviceId, CancellationToken ct)
    {
        var keys = await session.Query<DeviceApiKey>().Where(k => k.DeviceId == deviceId && k.RevokedAt == null).ToListAsync(ct);
        foreach (var k in keys)
        {
            k.RevokedAt = DateTimeOffset.UtcNow;
            session.Store(k);
        }
    }
}
