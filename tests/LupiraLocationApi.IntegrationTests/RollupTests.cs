using System.Net.Http.Json;
using Lupira.Testing.Postgres;
using LupiraLocationApi.Core.Application.Telemetry;
using LupiraLocationApi.Core.Domain.Telemetry;
using LupiraLocationApi.Core.Dtos.Location;
using Marten;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LupiraLocationApi.IntegrationTests;

/// <summary>Rollup behaviour across local midnight and data gaps, trip mode/speed, place labels, and the version-triggered
/// rebuild.</summary>
public sealed class RollupTests(LocationApiTestFactory factory) : IntegrationTest(factory)
{
    private static readonly TimeZoneInfo Tz = TimeZoneInfo.FindSystemTimeZoneById("Europe/Stockholm");

    [Fact]
    public async Task A_stay_across_local_midnight_is_one_visit()
    {
        var api = Factory.ApiClient("alice@x.test");
        var (pid, key, deviceId) = await SetupDeviceAsync(api);
        var (day, midnight) = PastMidnight();

        var lines = new List<string>();
        long seq = 1;
        for (var t = midnight.AddHours(-4); t <= midnight.AddHours(2); t = t.AddMinutes(10)) lines.Add(Fix(seq++, t, 59.300, 18.000));
        await IngestLocationAsync(key, lines);
        await RollupAsync(pid, deviceId, day.AddDays(-1));
        await RollupAsync(pid, deviceId, day);

        var visit = Assert.Single((await api.GetFromJsonAsync<List<LocationVisitDto>>($"/location/visits?from={Q(midnight)}&to={Q(midnight.AddHours(1))}"))!);
        Assert.Equal(midnight.AddHours(-4), visit.ArriveTs);
        Assert.Equal(midnight.AddHours(2), visit.DepartTs);
        var summary = await api.GetFromJsonAsync<DailyLocationSummaryDto>($"/location/summary?date={day:yyyy-MM-dd}");
        Assert.Equal(120, Assert.Single(summary!.Places).Minutes, 3);
    }

    [Fact]
    public async Task A_trip_across_local_midnight_is_kept()
    {
        var api = Factory.ApiClient("alice@x.test");
        var (pid, key, deviceId) = await SetupDeviceAsync(api);
        var (day, midnight) = PastMidnight();

        var lines = new List<string>();
        long seq = 1;
        for (var k = 0; k < 10; k++) lines.Add(Fix(seq++, midnight.AddMinutes(-60 + (k * 5)), 59.300, 18.000));
        lines.Add(Fix(seq++, midnight.AddMinutes(-5), 59.310, 18.000));
        lines.Add(Fix(seq++, midnight.AddMinutes(5), 59.330, 18.000));
        for (var k = 0; k < 10; k++) lines.Add(Fix(seq++, midnight.AddMinutes(15 + (k * 5)), 59.340, 18.000));
        await IngestLocationAsync(key, lines);
        await RollupAsync(pid, deviceId, day.AddDays(-1));
        await RollupAsync(pid, deviceId, day);

        var trip = Assert.Single((await api.GetFromJsonAsync<List<LocationTripDto>>($"/location/trips?from={Q(midnight.AddHours(-2))}&to={Q(midnight.AddHours(2))}"))!);
        Assert.True(trip.StartTs < midnight && trip.EndTs > midnight);
        Assert.Equal(2, (await api.GetFromJsonAsync<List<LocationVisitDto>>($"/location/visits?from={Q(midnight.AddHours(-2))}&to={Q(midnight.AddHours(2))}"))!.Count);
    }

    [Fact]
    public async Task Trip_mode_and_speed_come_from_displacement()
    {
        var api = Factory.ApiClient("alice@x.test");
        var (pid, key, deviceId) = await SetupDeviceAsync(api);
        var (day, baseTs) = SafeDay();

        var lines = new List<string>();
        long seq = 1;
        for (var k = 0; k < 9; k++) lines.Add(Fix(seq++, baseTs.AddMinutes(k * 2), 59.300, 18.000));
        lines.Add(Fix(seq++, baseTs.AddMinutes(20), 59.330, 18.000));
        lines.Add(Fix(seq++, baseTs.AddMinutes(28), 59.360, 18.000));
        for (var k = 0; k < 9; k++) lines.Add(Fix(seq++, baseTs.AddMinutes(34 + (k * 2)), 59.380, 18.000));
        await IngestLocationAsync(key, lines);
        await RollupAsync(pid, deviceId, day);

        var trip = Assert.Single((await api.GetFromJsonAsync<List<LocationTripDto>>($"/location/trips?from={Q(baseTs)}&to={Q(baseTs.AddHours(2))}"))!);
        Assert.Equal(MotionActivity.Vehicle, trip.DominantActivity);
        Assert.Equal(trip.DistanceM / trip.DurationS, trip.AvgSpeedMps, 6);
    }

    [Fact]
    public async Task No_trip_spans_days_without_fixes()
    {
        var api = Factory.ApiClient("alice@x.test");
        var (_, key, _) = await SetupDeviceAsync(api);
        var day = LocalDay.Of(DateTimeOffset.UtcNow, Tz).AddDays(-8);
        var leave = LocalDay.StartUtc(day, Tz).AddHours(10);
        var back = LocalDay.StartUtc(day.AddDays(4), Tz).AddHours(10);

        var lines = new List<string>();
        long seq = 1;
        for (var k = 0; k < 9; k++) lines.Add(Fix(seq++, leave.AddMinutes(k * 2), 59.300, 18.000));
        for (var k = 0; k < 9; k++) lines.Add(Fix(seq++, back.AddMinutes(k * 2), 59.440, 24.750));
        await IngestLocationAsync(key, lines);
        await RunPassAsync();

        Assert.Equal(2, (await api.GetFromJsonAsync<List<LocationVisitDto>>($"/location/visits?from={Q(leave.AddHours(-1))}&to={Q(back.AddHours(1))}"))!.Count);
        Assert.Empty((await api.GetFromJsonAsync<List<LocationTripDto>>($"/location/trips?from={Q(leave.AddHours(-1))}&to={Q(back.AddHours(1))}"))!);
        var middle = await api.GetFromJsonAsync<DailyLocationSummaryDto>($"/location/summary?date={day.AddDays(2):yyyy-MM-dd}");
        Assert.Equal(0, middle!.TimeInMotionS);
    }

    [Fact]
    public async Task A_hole_in_the_data_splits_the_trip()
    {
        var api = Factory.ApiClient("alice@x.test");
        var (pid, key, deviceId) = await SetupDeviceAsync(api);
        var day = LocalDay.Of(DateTimeOffset.UtcNow, Tz).AddDays(-3);
        var start = LocalDay.StartUtc(day, Tz).AddHours(8);

        var lines = new List<string>();
        long seq = 1;
        for (var k = 0; k < 9; k++) lines.Add(Fix(seq++, start.AddMinutes(k * 2), 59.300, 18.000));
        for (var k = 0; k < 3; k++) lines.Add(Fix(seq++, start.AddMinutes(20 + (k * 4)), 59.305 + (k * 0.005), 18.000));
        for (var k = 0; k < 3; k++) lines.Add(Fix(seq++, start.AddMinutes(148 + (k * 4)), 59.330 + (k * 0.005), 18.000));
        for (var k = 0; k < 9; k++) lines.Add(Fix(seq++, start.AddMinutes(160 + (k * 2)), 59.350, 18.000));
        await IngestLocationAsync(key, lines);
        await RollupAsync(pid, deviceId, day);

        var visits = (await api.GetFromJsonAsync<List<LocationVisitDto>>($"/location/visits?from={Q(start)}&to={Q(start.AddHours(4))}"))!;
        var trips = (await api.GetFromJsonAsync<List<LocationTripDto>>($"/location/trips?from={Q(start)}&to={Q(start.AddHours(4))}"))!;
        Assert.Equal(2, visits.Count);
        Assert.Equal(2, trips.Count);
        Assert.Equal(visits[0].Id, trips[0].FromVisitId);
        Assert.Null(trips[0].ToVisitId);
        Assert.Null(trips[1].FromVisitId);
        Assert.Equal(visits[1].Id, trips[1].ToVisitId);
        Assert.Equal(start.AddMinutes(28), trips[0].EndTs);
        Assert.Equal(start.AddMinutes(148), trips[1].StartTs);
        var summary = await api.GetFromJsonAsync<DailyLocationSummaryDto>($"/location/summary?date={day:yyyy-MM-dd}");
        Assert.Equal(24 * 60, summary!.TimeInMotionS, 3);
    }

    [Fact]
    public async Task Visits_and_daily_places_are_labelled_from_the_raw_centroid()
    {
        var api = Factory.ApiClient("alice@x.test");
        var (pid, key, deviceId) = await SetupDeviceAsync(api);
        var day = LocalDay.Of(DateTimeOffset.UtcNow, Tz).AddDays(-3);
        var start = LocalDay.StartUtc(day, Tz).AddHours(8);

        var lines = new List<string>();
        for (var k = 0; k < 9; k++) lines.Add(Fix(k + 1, start.AddMinutes(k * 2), 59.30042, 18.00037));
        await IngestLocationAsync(key, lines);
        await RollupAsync(pid, deviceId, day);

        var label = FakePlaceLabeler.LabelFor(59.30042, 18.00037);
        var visit = Assert.Single((await api.GetFromJsonAsync<List<LocationVisitDto>>($"/location/visits?from={Q(start)}&to={Q(start.AddHours(1))}"))!);
        Assert.Equal(label, visit.PlaceLabel);
        var summary = await api.GetFromJsonAsync<DailyLocationSummaryDto>($"/location/summary?date={day:yyyy-MM-dd}");
        Assert.Equal(label, Assert.Single(summary!.Places).Label);
    }

    [Fact]
    public async Task Rollup_pass_rebuilds_the_retention_window_on_a_version_bump()
    {
        var api = Factory.ApiClient("alice@x.test");
        var (_, key, _) = await SetupDeviceAsync(api);
        var old = DateTimeOffset.UtcNow.AddDays(-10);

        var lines = new List<string>();
        for (var k = 0; k < 9; k++) lines.Add(Fix(k + 1, old.AddMinutes(k * 2), 59.300, 18.000));
        await IngestLocationAsync(key, lines);

        using (var scope = Factory.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<LocationRollupPass>().RunAsync(DateTimeOffset.UtcNow, 90);

        Assert.Single((await api.GetFromJsonAsync<List<LocationVisitDto>>($"/location/visits?from={Q(old.AddHours(-1))}&to={Q(old.AddHours(1))}"))!);
        await using var session = Store.QuerySession();
        var checkpoint = await session.LoadAsync<LocationRollupCheckpoint>(LocationRollupCheckpoint.SingletonId);
        Assert.Equal(TripVisitService.AlgorithmVersion, checkpoint!.AlgorithmVersion);
    }

    [Fact]
    public async Task Rollup_pass_rolls_up_fixes_that_arrive_late()
    {
        var api = Factory.ApiClient("alice@x.test");
        var (_, key, _) = await SetupDeviceAsync(api);
        await IngestLocationAsync(key, [Fix(1, DateTimeOffset.UtcNow.AddMinutes(-1), 59.300, 18.000)]);
        await RunPassAsync();

        var late = DateTimeOffset.UtcNow.AddDays(-5);
        var lines = new List<string>();
        for (var k = 0; k < 9; k++) lines.Add(Fix(k + 2, late.AddMinutes(k * 2), 59.300, 18.000));
        await IngestLocationAsync(key, lines);
        await RunPassAsync();

        Assert.Single((await api.GetFromJsonAsync<List<LocationVisitDto>>($"/location/visits?from={Q(late.AddHours(-1))}&to={Q(late.AddHours(1))}"))!);
    }

    private async Task RunPassAsync()
    {
        using var scope = Factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<LocationRollupPass>().RunAsync(DateTimeOffset.UtcNow, 90);
    }

    /// <summary>A local midnight three days back, and the local day it starts.</summary>
    private static (DateOnly Day, DateTimeOffset Midnight) PastMidnight()
    {
        var day = LocalDay.Of(DateTimeOffset.UtcNow, Tz).AddDays(-3);
        return (day, LocalDay.StartUtc(day, Tz));
    }
}
