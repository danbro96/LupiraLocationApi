using Lupira.Postgres.Partitions;
using LupiraLocationApi.Core.Application.Telemetry;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>Registers the location telemetry subsystem (raw-Npgsql ingest/query + derived intelligence) into DI.</summary>
public static class TelemetryServiceCollectionExtensions
{
    public static IServiceCollection AddLocationTelemetry(this IServiceCollection services)
    {
        services.AddSingleton(new PartitionManager("telemetry"));
        services.AddScoped<TrackingStateService>();
        services.TryAddSingleton<IPlaceLabeler, NullPlaceLabeler>();
        services.AddScoped<LocationIngestService>();
        services.AddScoped<LocationQueryService>();
        services.AddScoped<TripVisitService>();
        services.AddScoped<LocationRollupPass>();
        return services;
    }
}
