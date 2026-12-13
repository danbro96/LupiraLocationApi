using LupiraLocationApi.Core.Dtos.Devices;
using LupiraLocationApi.Handlers;

namespace LupiraLocationApi.Endpoints;

public static class DevicesEndpoints
{
    public static IEndpointRouteBuilder MapDevices(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/devices").RequireAuthorization("ApiPolicy").WithTags("Devices");

        g.MapGet("/", (DevicesHandler h, CancellationToken ct) => h.ListAsync(ct))
            .WithSummary("List the caller's registered location-tracking devices.")
            .Produces<List<DeviceDto>>(StatusCodes.Status200OK)
            .WithName("ListDevices");

        g.MapPost("/", (RegisterDeviceRequest body, DevicesHandler h, CancellationToken ct) => h.RegisterAsync(body, ct))
            .WithSummary("Register a device, or re-key the caller's active device with the same external id; returns the one-time ingest API key.")
            .Produces<RegisterDeviceResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .WithName("RegisterDevice");

        g.MapPut("/{id:guid}", (Guid id, RenameDeviceRequest body, DevicesHandler h, CancellationToken ct) => h.RenameAsync(id, body, ct))
            .WithSummary("Rename a device.")
            .Produces<DeviceDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .WithName("RenameDevice");

        g.MapPut("/{id:guid}/external-id", (Guid id, SetDeviceExternalIdRequest body, DevicesHandler h, CancellationToken ct) => h.SetExternalIdAsync(id, body, ct))
            .WithSummary("Record a device's own stable id, so a registration with it re-keys this device.")
            .Produces<DeviceDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithName("SetDeviceExternalId");

        g.MapDelete("/{id:guid}", (Guid id, DevicesHandler h, CancellationToken ct) => h.RetireAsync(id, ct))
            .WithSummary("Retire a device (revokes its ingest keys).")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .WithName("RetireDevice");
        return app;
    }
}
