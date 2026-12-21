// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // payload redaction is experimental

namespace GoldBull.Web.NetTiller;

/// <summary>
/// The sample's RESTCONF endpoints, mapped only when <c>Sample:RestConf:Enabled</c> is set. A device of the inventory is reached on the port of its
/// <c>endpoint.restconf.port</c> attribute, and the write passes the <see cref="RestConfWriteGate"/>. The leaves of a payload whose names are secret
/// (<c>PayloadRedaction:RedactedNames</c>) are masked before it is returned; that is no substitute for authentication in front of the endpoints.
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

		RouteGroupBuilder restConf = routes.MapGroup("/devices/{host}/restconf").AddEndpointFilter(NetTillerProblems.HandleAsync).AddEndpointFilter(HandleAsync);
		restConf.MapGet(string.Empty, ReadAsync);
		restConf.MapPut(string.Empty, WriteAsync);

		return routes;
	}

	// What only these endpoints can raise; everything else goes on to NetTillerProblems.
	private static async ValueTask<object?> HandleAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
	{
		try
		{
			return await next(context).ConfigureAwait(false);
		}
		catch (ArgumentException exception)
		{
			// A path or a body that the package refuses before anything is sent; its messages never repeat the value.
			return Results.Problem(title: "Invalid request", detail: exception.Message, statusCode: StatusCodes.Status400BadRequest);
		}
		catch (DeviceUnsupportedException exception) when (exception.Message.Contains(RestConfWriteGate.DENIED, StringComparison.Ordinal))
		{
			return Results.Problem(title: "The write was refused", detail: exception.Message, statusCode: StatusCodes.Status403Forbidden);
		}
	}

	// GET /devices/{host}/restconf?path=ex:interfaces/interface=eth0: the resource under /data, with secret leaves masked.
	private static async Task<IResult> ReadAsync(string host, string path, DeviceInventory inventory, IRestConfClient client, NameBasedPayloadRedactor redactor, HttpContext context)
	{
		if (!inventory.TryFind(host, DeviceInventory.DEFAULT_DOMAIN, out InventoryDevice? device, out bool ambiguous))
		{
			return DeviceEndpoints.Unresolved(host, ambiguous);
		}

		RestConfResponse response = await client.GetAsync(DeviceInventory.RestConfTargetFor(device), new RestConfRequest { Path = path }, context.RequestAborted).ConfigureAwait(false);
		return Answer(response, redactor);
	}

	// PUT /devices/{host}/restconf?path=...: replaces the resource with the JSON body; the intent is `restconf put /data/<path>`.
	private static async Task<IResult> WriteAsync(string host, string path, DeviceInventory inventory, IRestConfClient client, NameBasedPayloadRedactor redactor, HttpContext context)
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
		return Answer(response, redactor);
	}

	private static IResult Answer(RestConfResponse response, NameBasedPayloadRedactor redactor)
	{
		if (response.Payload is not { } payload)
		{
			return Results.StatusCode(response.StatusCode);
		}

		bool xml = payload.Encoding == RestConfEncoding.Xml;
		OperationPayload masked = redactor.Redact(new OperationPayload(xml ? PayloadFormat.Xml : PayloadFormat.Json, payload.Content), new PayloadRedactionContext("restconf", "restconf.get", IsRequest: false));
		return Results.Content(masked.Content, xml ? XML : JSON, Encoding.UTF8, response.StatusCode);
	}
}
