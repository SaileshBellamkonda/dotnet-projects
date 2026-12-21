// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Web.NetTiller;

/// <summary>
/// The sample's RESTCONF endpoints, mapped only when <c>Sample:RestConf:Enabled</c> is set. A device of the inventory is reached on the port of its
/// <c>endpoint.restconf.port</c> attribute, and the write passes the <see cref="RestConfWriteGate"/>.
/// </summary>
internal static class RestConfEndpoints
{
	private const string JSON = "application/yang-data+json";

	private const string XML = "application/yang-data+xml";

	/// <summary>Maps the endpoints.</summary>
	/// <param name="routes">The route builder.</param>
	/// <returns>The same route builder.</returns>
	public static IEndpointRouteBuilder MapRestConfEndpoints(this IEndpointRouteBuilder routes)
	{
		ArgumentNullException.ThrowIfNull(routes);

		RouteGroupBuilder restConf = routes.MapGroup("/devices/{host}/restconf").AddEndpointFilter(NetTillerProblems.HandleAsync);
		restConf.MapGet(string.Empty, ReadAsync);
		restConf.MapPut(string.Empty, WriteAsync);

		return routes;
	}

	// GET /devices/{host}/restconf?path=ex:interfaces/interface=eth0: the resource under /data, as the device states it.
	private static async Task<IResult> ReadAsync(string host, string path, DeviceInventory inventory, IRestConfClient client, HttpContext context)
	{
		if (!inventory.TryFind(host, DeviceInventory.DEFAULT_DOMAIN, out InventoryDevice? device, out bool ambiguous))
		{
			return DeviceEndpoints.Unresolved(host, ambiguous);
		}

		RestConfResponse response = await client.GetAsync(DeviceInventory.RestConfTargetFor(device), new RestConfRequest { Path = path }, context.RequestAborted).ConfigureAwait(false);
		return Answer(response);
	}

	// PUT /devices/{host}/restconf?path=...: replaces the resource with the JSON body; the intent is `restconf put /data/<path>`.
	private static async Task<IResult> WriteAsync(string host, string path, DeviceInventory inventory, IRestConfClient client, HttpContext context)
	{
		if (!inventory.TryFind(host, DeviceInventory.DEFAULT_DOMAIN, out InventoryDevice? device, out bool ambiguous))
		{
			return DeviceEndpoints.Unresolved(host, ambiguous);
		}

		using StreamReader reader = new(context.Request.Body, Encoding.UTF8);
		string body = await reader.ReadToEndAsync(context.RequestAborted).ConfigureAwait(false);

		RestConfResponse response = await client.PutAsync(
			DeviceInventory.RestConfTargetFor(device),
			new RestConfRequest { Path = path, Body = new RestConfPayload { Encoding = RestConfEncoding.Json, Content = body } },
			context.RequestAborted).ConfigureAwait(false);
		return Answer(response);
	}

	private static IResult Answer(RestConfResponse response) => response.Payload is { } payload
		? Results.Content(payload.Content, payload.Encoding == RestConfEncoding.Xml ? XML : JSON, Encoding.UTF8, response.StatusCode)
		: Results.StatusCode(response.StatusCode);
}
