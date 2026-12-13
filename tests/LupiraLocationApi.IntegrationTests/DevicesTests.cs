using System.Net;
using System.Net.Http.Json;
using Lupira.Testing.Postgres;
using LupiraLocationApi.Core.Domain;
using LupiraLocationApi.Core.Dtos.Devices;
using Xunit;

namespace LupiraLocationApi.IntegrationTests;

public sealed class DevicesTests(LocationApiTestFactory factory) : IntegrationTest(factory)
{
    [Fact]
    public async Task Register_then_list_rename_retire_lifecycle()
    {
        var api = Factory.ApiClient("alice@x.test");

        var reg = await RegisterDeviceAsync(api, "Tracker", "GPS Tracker");
        Assert.False(string.IsNullOrWhiteSpace(reg.ApiKey));
        Assert.Contains('.', reg.ApiKey);
        Assert.Equal(DeviceKind.Tracker, reg.Device.Kind);

        Assert.Single((await api.GetFromJsonAsync<List<DeviceDto>>("/devices"))!);

        var rename = await api.PutAsJsonAsync($"/devices/{reg.Device.Id}", new RenameDeviceRequest { Label = "Trip Tracker" });
        rename.EnsureSuccessStatusCode();
        Assert.Equal("Trip Tracker", (await rename.Content.ReadFromJsonAsync<DeviceDto>())!.Label);

        Assert.Equal(HttpStatusCode.NoContent, (await api.DeleteAsync($"/devices/{reg.Device.Id}")).StatusCode);
    }

    [Fact]
    public async Task Register_with_empty_label_is_400()
    {
        var api = Factory.ApiClient("alice@x.test");
        var resp = await api.PostAsJsonAsync("/devices", new RegisterDeviceRequest { Kind = DeviceKind.Phone, Label = "  " });
        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
    }

    [Fact]
    public async Task Register_with_unknown_kind_is_400()
    {
        var api = Factory.ApiClient("alice@x.test");
        // Raw JSON: an out-of-range DeviceKind name fails enum deserialization (no longer a service-layer branch).
        var resp = await api.PostAsJsonAsync("/devices", new { kind = "Toaster", label = "Kitchen" });
        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
    }

    [Fact]
    public async Task Devices_are_isolated_per_user()
    {
        var a = Factory.ApiClient("a@x.test");
        var regA = await RegisterDeviceAsync(a);

        var b = Factory.ApiClient("b@x.test");
        var bList = (await b.GetFromJsonAsync<List<DeviceDto>>("/devices"))!;
        Assert.DoesNotContain(bList, d => d.Id == regA.Device.Id);
        Assert.Empty(bList);
    }

    [Fact]
    public async Task Another_user_cannot_rename_or_retire_my_device()
    {
        var a = Factory.ApiClient("a@x.test");
        var regA = await RegisterDeviceAsync(a);

        var b = Factory.ApiClient("b@x.test");
        Assert.Equal(HttpStatusCode.NotFound, (await b.PutAsJsonAsync($"/devices/{regA.Device.Id}", new RenameDeviceRequest { Label = "Hijack" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await b.DeleteAsync($"/devices/{regA.Device.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await b.PutAsJsonAsync($"/devices/{regA.Device.Id}/external-id", new SetDeviceExternalIdRequest { ExternalId = "android-b" })).StatusCode);
    }

    [Fact]
    public async Task Rename_missing_device_is_404()
    {
        var api = Factory.ApiClient("alice@x.test");
        var resp = await api.PutAsJsonAsync($"/devices/{Guid.NewGuid()}", new RenameDeviceRequest { Label = "X" });
        Assert.Equal(HttpStatusCode.NotFound, resp.StatusCode);
    }

    [Fact]
    public async Task Rename_with_empty_label_is_400()
    {
        var api = Factory.ApiClient("alice@x.test");
        var reg = await RegisterDeviceAsync(api);
        var resp = await api.PutAsJsonAsync($"/devices/{reg.Device.Id}", new RenameDeviceRequest { Label = "  " });
        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
    }

    [Fact]
    public async Task Retire_missing_device_is_404()
    {
        var api = Factory.ApiClient("alice@x.test");
        Assert.Equal(HttpStatusCode.NotFound, (await api.DeleteAsync($"/devices/{Guid.NewGuid()}")).StatusCode);
    }

    [Fact]
    public async Task Retire_twice_is_404_on_second()
    {
        var api = Factory.ApiClient("alice@x.test");
        var reg = await RegisterDeviceAsync(api);
        Assert.Equal(HttpStatusCode.NoContent, (await api.DeleteAsync($"/devices/{reg.Device.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await api.DeleteAsync($"/devices/{reg.Device.Id}")).StatusCode);
    }

    [Fact]
    public async Task Retired_device_key_can_no_longer_ingest()
    {
        var api = Factory.ApiClient("alice@x.test");
        var reg = await RegisterDeviceAsync(api);
        var key = Factory.DeviceKeyClient(reg.ApiKey);

        Assert.Equal(HttpStatusCode.Accepted, (await PostNdjson(key, "/ingest/location", [Fix(1, DateTimeOffset.UtcNow.AddMinutes(-1), 59.3, 18.0)])).StatusCode);
        await api.DeleteAsync($"/devices/{reg.Device.Id}");
        Assert.Equal(HttpStatusCode.Unauthorized, (await PostNdjson(key, "/ingest/location", [Fix(2, DateTimeOffset.UtcNow, 59.3, 18.0)])).StatusCode);
    }

    [Fact]
    public async Task Register_with_same_external_id_rekeys_the_same_device()
    {
        var api = Factory.ApiClient("alice@x.test");
        var first = await RegisterPhoneAsync(api, "android-1");
        var oldKey = Factory.DeviceKeyClient(first.ApiKey);
        Assert.Equal(HttpStatusCode.Accepted, (await PostNdjson(oldKey, "/ingest/location", [Fix(41, DateTimeOffset.UtcNow.AddMinutes(-2), 59.3, 18.0)])).StatusCode);
        Assert.Null(first.LastSeq);

        var second = await RegisterPhoneAsync(api, " android-1 ");

        Assert.Equal(first.Device.Id, second.Device.Id);
        Assert.NotEqual(first.ApiKey, second.ApiKey);
        Assert.Equal(41, second.LastSeq);
        Assert.Equal(HttpStatusCode.Unauthorized, (await PostNdjson(oldKey, "/ingest/location", [Fix(42, DateTimeOffset.UtcNow.AddMinutes(-1), 59.3, 18.0)])).StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, (await PostNdjson(Factory.DeviceKeyClient(second.ApiKey), "/ingest/location", [Fix(42, DateTimeOffset.UtcNow.AddMinutes(-1), 59.3, 18.0)])).StatusCode);
        Assert.Single((await api.GetFromJsonAsync<List<DeviceDto>>("/devices"))!);
    }

    [Fact]
    public async Task Register_without_external_id_always_creates_a_device()
    {
        var api = Factory.ApiClient("alice@x.test");
        var a = await RegisterDeviceAsync(api);
        var b = await RegisterDeviceAsync(api);
        Assert.NotEqual(a.Device.Id, b.Device.Id);
    }

    [Fact]
    public async Task External_id_of_a_retired_device_registers_a_new_device()
    {
        var api = Factory.ApiClient("alice@x.test");
        var first = await RegisterPhoneAsync(api, "android-1");
        await api.DeleteAsync($"/devices/{first.Device.Id}");

        var second = await RegisterPhoneAsync(api, "android-1");
        Assert.NotEqual(first.Device.Id, second.Device.Id);
        Assert.Null(second.LastSeq);
    }

    [Fact]
    public async Task External_id_is_matched_per_principal()
    {
        var alice = Factory.ApiClient("alice@x.test");
        var regA = await RegisterPhoneAsync(alice, "android-1");

        var regB = await RegisterPhoneAsync(Factory.ApiClient("bob@x.test"), "android-1");

        Assert.NotEqual(regA.Device.Id, regB.Device.Id);
        Assert.Equal(HttpStatusCode.Accepted, (await PostNdjson(Factory.DeviceKeyClient(regA.ApiKey), "/ingest/location", [Fix(1, DateTimeOffset.UtcNow.AddMinutes(-1), 59.3, 18.0)])).StatusCode);
    }

    [Fact]
    public async Task Set_external_id_binds_a_device_for_rekeying()
    {
        var api = Factory.ApiClient("alice@x.test");
        var reg = await RegisterDeviceAsync(api);

        var bind = await api.PutAsJsonAsync($"/devices/{reg.Device.Id}/external-id", new SetDeviceExternalIdRequest { ExternalId = "android-1" });
        bind.EnsureSuccessStatusCode();
        Assert.Equal("android-1", (await bind.Content.ReadFromJsonAsync<DeviceDto>())!.ExternalId);

        Assert.Equal(reg.Device.Id, (await RegisterPhoneAsync(api, "android-1")).Device.Id);
    }

    [Fact]
    public async Task Set_external_id_held_by_another_active_device_is_409()
    {
        var api = Factory.ApiClient("alice@x.test");
        await RegisterPhoneAsync(api, "android-1");
        var other = await RegisterDeviceAsync(api);

        var resp = await api.PutAsJsonAsync($"/devices/{other.Device.Id}/external-id", new SetDeviceExternalIdRequest { ExternalId = "android-1" });
        Assert.Equal(HttpStatusCode.Conflict, resp.StatusCode);
    }

    [Fact]
    public async Task Set_blank_external_id_is_400()
    {
        var api = Factory.ApiClient("alice@x.test");
        var reg = await RegisterDeviceAsync(api);
        var resp = await api.PutAsJsonAsync($"/devices/{reg.Device.Id}/external-id", new SetDeviceExternalIdRequest { ExternalId = " " });
        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
    }

    private static async Task<RegisterDeviceResponse> RegisterPhoneAsync(HttpClient api, string externalId)
    {
        var resp = await api.PostAsJsonAsync("/devices", new RegisterDeviceRequest { Kind = DeviceKind.Phone, Label = "This phone", ExternalId = externalId });
        resp.EnsureSuccessStatusCode();
        return (await resp.Content.ReadFromJsonAsync<RegisterDeviceResponse>())!;
    }
}
