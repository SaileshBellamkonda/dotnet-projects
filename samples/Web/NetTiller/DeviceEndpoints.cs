// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Net.Http.Headers;

namespace GoldBull.Web.NetTiller;

/// <summary>
/// The sample's minimal API. Every handler takes <see cref="HttpContext.RequestAborted"/> from its <see cref="HttpContext"/>
/// and passes it to NetTiller, so a client that hangs up cancels the SSH operation.
/// </summary>
internal static class DeviceEndpoints
{
	/// <summary>Maps the endpoints.</summary>
	/// <param name="routes">The route builder.</param>
	/// <returns>The same route builder.</returns>
	public static IEndpointRouteBuilder MapDeviceEndpoints(this IEndpointRouteBuilder routes)
	{
		ArgumentNullException.ThrowIfNull(routes);

		routes.MapGet("/drivers", ListDrivers);
		routes.MapGet("/devices", ListDevices);

		RouteGroupBuilder devices = routes.MapGroup("/devices").AddEndpointFilter(NetTillerProblems.HandleAsync);
		devices.MapPost("/{host}/show", ShowAsync);
		devices.MapGet("/{host}/config", GetConfigAsync);
		devices.MapPost("/{host}/probe", ProbeAsync);

		routes.MapGroup("/lab").AddEndpointFilter(NetTillerProblems.HandleAsync).MapGet("/{host}/version", GetLabVersionAsync);

		return routes;
	}

	private static IResult ListDrivers(DeviceDriverRegistry registry)
	{
		List<string> deviceTypes = [.. registry.DeviceTypes.Order(StringComparer.Ordinal)];
		return Results.Ok(new DriversResponse(deviceTypes.Count, deviceTypes));
	}

	private static IResult ListDevices(DeviceInventory inventory) => Results.Ok(inventory.All
		.Select(static device => new DeviceSummary(device.Name, device.Host, device.Port, device.DeviceType, device.Domain)));

	// POST /devices/{host}/show: run a read-only command on a device of the default credential domain, optionally parsed.
	private static async Task<IResult> ShowAsync(
		string host,
		ShowRequest request,
		DeviceInventory inventory,
		IOptionsMonitor<SampleOptions> sampleOptions,
		ConfigSnapshotService snapshots,
		INetTillerClient client,
		HttpContext context)
	{
		if (!inventory.TryFind(host, DeviceInventory.DEFAULT_DOMAIN, out InventoryDevice? device, out bool ambiguous))
		{
			return Unresolved(host, ambiguous);
		}

		if (CommandPolicy.Refusal(request.Command, sampleOptions.CurrentValue.AllowedCommandPrefixes) is { } refusal)
		{
			return Results.ValidationProblem(new Dictionary<string, string[]> { ["command"] = [refusal] });
		}

		CommandResult result = await client.SendCommandAsync(
			DeviceInventory.TargetFor(device),
			request.Command!,
			new CommandOptions { ParseOutput = request.Parse },
			context.RequestAborted).ConfigureAwait(false);

		return Results.Ok(new ShowResponse(
			device.Name,
			result.Command,
			snapshots.RedactForDisplay(result.Output, DeviceInventory.DEFAULT_DOMAIN),
			result.Parsed,
			result.ParseError,
			result.Duration.TotalMilliseconds));
	}

	// GET /devices/{host}/config: the redacted, normalized configuration; the ETag is the hash of the normalized original. A request
	// whose If-None-Match names that tag, or is "*", gets 304 without the text; the device is still read, to know the hash.
	private static async Task<IResult> GetConfigAsync(
		string host,
		DeviceInventory inventory,
		INetTillerClient client,
		ConfigNormalizer normalizer,
		HttpContext context,
		ConfigSource source = ConfigSource.Running)
	{
		if (!inventory.TryFind(host, DeviceInventory.DEFAULT_DOMAIN, out InventoryDevice? device, out bool ambiguous))
		{
			return Unresolved(host, ambiguous);
		}

		ConfigSnapshot snapshot = await ConfigSnapshotService.CaptureAsync(device, client, normalizer, source, context.RequestAborted).ConfigureAwait(false);

		EntityTagHeaderValue current = new($"\"{snapshot.Sha256}\"");
		context.Response.Headers.ETag = current.ToString();
		if (context.Request.GetTypedHeaders().IfNoneMatch.Any(tag => tag.Equals(EntityTagHeaderValue.Any) || tag.Compare(current, useStrongComparison: false)))
		{
			return Results.StatusCode(StatusCodes.Status304NotModified);
		}

		return Results.Text(snapshot.Text, "text/plain", Encoding.UTF8);
	}

	// POST /devices/{host}/probe: connect, find the prompt, disconnect; a failed connect is reported in the body, not thrown.
	private static async Task<IResult> ProbeAsync(
		string host,
		DeviceInventory inventory,
		INetTillerClient client,
		HttpContext context)
	{
		if (!inventory.TryFind(host, DeviceInventory.DEFAULT_DOMAIN, out InventoryDevice? device, out bool ambiguous))
		{
			return Unresolved(host, ambiguous);
		}

		DeviceProbeResult result = await client.TestConnectionAsync(DeviceInventory.TargetFor(device), context.RequestAborted).ConfigureAwait(false);
		return Results.Ok(result);
	}

	// GET /lab/{host}/version: the same API against a second credential domain, injected with [FromKeyedServices("lab")].
	private static async Task<IResult> GetLabVersionAsync(
		string host,
		DeviceInventory inventory,
		ConfigSnapshotService snapshots,
		IOptionsMonitor<NetTillerOptions> netTillerOptions,
		[FromKeyedServices(DeviceInventory.LAB_DOMAIN)] INetTillerClient lab,
		HttpContext context)
	{
		if (!inventory.TryFind(host, DeviceInventory.LAB_DOMAIN, out InventoryDevice? device, out bool ambiguous))
		{
			return Unresolved(host, ambiguous);
		}

		string? deviceType = device.DeviceType ?? netTillerOptions.Get(DeviceInventory.LAB_DOMAIN).DeviceType;
		string command = string.Equals(deviceType, "linux", StringComparison.OrdinalIgnoreCase) ? "uname -sr" : "show version";

		CommandResult result = await lab.SendCommandAsync(
			DeviceInventory.TargetFor(device),
			command,
			new CommandOptions { ParseOutput = command.StartsWith("show ", StringComparison.Ordinal) },
			context.RequestAborted).ConfigureAwait(false);

		return Results.Ok(new VersionResponse(
			DeviceInventory.LAB_DOMAIN,
			device.Name,
			result.Command,
			snapshots.RedactForDisplay(result.Output, DeviceInventory.LAB_DOMAIN),
			result.Parsed));
	}

	internal static IResult Unresolved(string host, bool ambiguous) => ambiguous
		? Results.Problem(
			title: "Ambiguous host",
			detail: $"Several devices of the Sample:Inventory have the host '{host}'. Use the device name.",
			statusCode: StatusCodes.Status409Conflict)
		: Results.Problem(
			title: "Unknown device",
			detail: $"'{host}' is not in the Sample:Inventory for this endpoint.",
			statusCode: StatusCodes.Status404NotFound);
}
