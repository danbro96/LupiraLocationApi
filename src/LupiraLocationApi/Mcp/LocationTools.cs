using System.ComponentModel;
using Lupira.Identity.Marten.AspNetCore;
using Lupira.Mcp;
using LupiraLocationApi.Core.Application;
using LupiraLocationApi.Core.Application.Telemetry;
using LupiraLocationApi.Core.Dtos.Devices;
using LupiraLocationApi.Core.Dtos.Location;
using LupiraLocationApi.Core.Dtos.Me;
using ModelContextProtocol.Server;

namespace LupiraLocationApi.Mcp;

/// <summary>
/// The agent's MCP surface. Read-only and derived/coarse by design: it exposes the caller's
/// materialized intelligence (visits, trips, daily rollups, coarse place-at, movement stats) but
/// never the raw lat·lon breadcrumb track. Tools call the SAME Core services as the REST handlers,
/// so there is no second source of truth. Identity comes from the bearer principal on the MCP
/// transport (<see cref="CurrentUser"/>); every call is scoped to that principal's own data via the
/// services' <c>principalId</c> filter.
/// </summary>
[McpServerToolType]
public sealed class LocationTools(CurrentUser user, DeviceService devices, LocationQueryService query, TripVisitService trips)
{
    [McpServerTool(Name = "whoami", UseStructuredContent = true)]
    [Description("Get the caller's resolved identity (local id, email, display name).")]
    public async Task<MeDto> WhoAmI(CancellationToken ct = default)
    {
        var u = await user.GetAsync(ct);
        return new MeDto { Id = u.Id, Email = u.Email, DisplayName = u.DisplayName };
    }

    [McpServerTool(Name = "list_devices", UseStructuredContent = true)]
    [Description("List the caller's registered devices (id, label, kind). Use a device id to scope movement_stats.")]
    public async Task<List<DeviceDto>> ListDevices(CancellationToken ct = default)
    {
        var pid = (await user.GetAsync(ct)).Id;
        return (await devices.ListAsync(pid, ct)).Require();
    }

    [McpServerTool(Name = "list_visits", UseStructuredContent = true)]
    [Description("List the caller's materialized location visits (stay-points) overlapping a time window, with coarse centroid, place label, and the longest gap between fixes (maxGapS; a long gap means the stay is inferred across missing data).")]
    public async Task<List<LocationVisitDto>> ListVisits(
        [Description("Window start, ISO-8601 (default: 24h before 'to').")] DateTimeOffset? from = null,
        [Description("Window end, ISO-8601 (default: now).")] DateTimeOffset? to = null,
        CancellationToken ct = default)
    {
        var pid = (await user.GetAsync(ct)).Id;
        var (f, t) = Range(from, to);
        return (await trips.VisitsAsync(pid, f, t, ct)).Require();
    }

    [McpServerTool(Name = "list_trips", UseStructuredContent = true)]
    [Description("List the caller's materialized trips (movement between stays) overlapping a time window: distance, duration, dominant activity, speeds.")]
    public async Task<List<LocationTripDto>> ListTrips(
        [Description("Window start, ISO-8601 (default: 24h before 'to').")] DateTimeOffset? from = null,
        [Description("Window end, ISO-8601 (default: now).")] DateTimeOffset? to = null,
        CancellationToken ct = default)
    {
        var pid = (await user.GetAsync(ct)).Id;
        var (f, t) = Range(from, to);
        return (await trips.TripsAsync(pid, f, t, ct)).Require();
    }

    [McpServerTool(Name = "daily_summary", UseStructuredContent = true)]
    [Description("Get the caller's per-day location rollup: total distance, time in motion vs stationary, visit count, and places visited.")]
    public async Task<DailyLocationSummaryDto> DailySummary(
        [Description("The local calendar day to summarize (date only, e.g. 2026-06-21).")] DateOnly date,
        CancellationToken ct = default)
    {
        var pid = (await user.GetAsync(ct)).Id;
        return (await trips.SummaryAsync(pid, date, ct)).Require();
    }

    [McpServerTool(Name = "place_at", UseStructuredContent = true)]
    [Description("Coarse 'where was I at this time' answer: a place label and coarsened coordinate (visit centroid or ~100 m place), never the raw fix. Source is none when no visit covers the time and no fix lies within 30 min.")]
    public async Task<PlaceLabelAtDto> PlaceAt(
        [Description("The timestamp to resolve, ISO-8601.")] DateTimeOffset ts,
        CancellationToken ct = default)
    {
        var pid = (await user.GetAsync(ct)).Id;
        return (await query.PlaceLabelAtAsync(pid, ts, ct)).Require();
    }

    [McpServerTool(Name = "movement_stats", UseStructuredContent = true)]
    [Description("Distance and speed statistics over a time window (no coordinates): total distance, avg/max speed, sample count.")]
    public async Task<TrackStatsDto> MovementStats(
        [Description("Restrict to a single device id (optional; aggregates all devices when omitted).")] Guid? deviceId = null,
        [Description("Window start, ISO-8601 (default: 24h before 'to').")] DateTimeOffset? from = null,
        [Description("Window end, ISO-8601 (default: now).")] DateTimeOffset? to = null,
        CancellationToken ct = default)
    {
        var pid = (await user.GetAsync(ct)).Id;
        var (f, t) = Range(from, to);
        return (await query.StatsAsync(pid, deviceId, f, t, ct)).Require();
    }

    /// <summary>Default window mirrors <c>LocationQueryHandler.Range()</c>: to = now, from = 24h before.</summary>
    private static (DateTimeOffset From, DateTimeOffset To) Range(DateTimeOffset? from, DateTimeOffset? to)
    {
        var t = to ?? DateTimeOffset.UtcNow;
        return (from ?? t.AddDays(-1), t);
    }
}
