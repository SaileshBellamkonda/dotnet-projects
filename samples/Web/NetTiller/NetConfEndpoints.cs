// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Mvc;

namespace GoldBull.Web.NetTiller;

/// <summary>
/// The sample's NETCONF endpoints, mapped only when <c>Sample:NetConf:Enabled</c> is set. A device of the inventory is reached over TLS on the port
/// of its <c>endpoint.netconf.port</c> attribute, with the client certificate that the host reads from the configured files. A change is a confirmed
/// commit that the device reverts unless it is confirmed in time, and every write passes <see cref="NetConfChangeControl"/>.
/// </summary>
internal static class NetConfEndpoints
{
	private const string PERSIST_ID_HEADER = "Persist-Id";

	private static readonly TimeSpan _confirmTimeout = TimeSpan.FromMinutes(2);

	/// <summary>Maps the endpoints.</summary>
	/// <param name="routes">The route builder.</param>
	/// <returns>The same route builder.</returns>
	public static IEndpointRouteBuilder MapNetConfEndpoints(this IEndpointRouteBuilder routes)
	{
		ArgumentNullException.ThrowIfNull(routes);

		RouteGroupBuilder netConf = routes.MapGroup("/devices/{host}/netconf").AddEndpointFilter(NetTillerProblems.HandleAsync).AddEndpointFilter(HandleAsync);
		netConf.MapGet("config", ReadAsync);
		netConf.MapPut("config", ApplyAsync);
		netConf.MapPost("confirm", ConfirmAsync);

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
			// A token that the package refuses before anything is sent; its messages never repeat the value.
			return Results.Problem(title: "Invalid request", detail: exception.Message, statusCode: StatusCodes.Status400BadRequest);
		}
		catch (DeviceUnsupportedException exception) when (exception.Message.Contains(NetConfChangeControl.REASON_PREFIX, StringComparison.Ordinal))
		{
			return Results.Problem(title: "The write was refused", detail: exception.Message, statusCode: StatusCodes.Status403Forbidden);
		}
	}

	// GET /devices/{host}/netconf/config?source=Running: one datastore (get-config), with secret leaves masked.
	private static async Task<IResult> ReadAsync(
		string host,
		DeviceInventory inventory,
		INetConfClient client,
		IOptionsMonitor<SampleOptions> options,
		NameBasedPayloadRedactor redactor,
		HttpContext context,
		NetConfDatastore source = NetConfDatastore.Running)
	{
		if (!inventory.TryFind(host, DeviceInventory.DEFAULT_DOMAIN, out InventoryDevice? device, out bool ambiguous))
		{
			return DeviceEndpoints.Unresolved(host, ambiguous);
		}

		DeviceTarget target = await TargetAsync(device, options.CurrentValue.NetConf, context.RequestAborted).ConfigureAwait(false);
		NetConfResult result = await client.GetConfigAsync(target, source, cancellationToken: context.RequestAborted).ConfigureAwait(false);
		OperationPayload masked = redactor.Redact(new OperationPayload(PayloadFormat.Xml, result.Xml ?? string.Empty), new PayloadRedactionContext("netconf", "netconf.get-config", IsRequest: false));

		return Results.Content(masked.Content, "application/xml", Encoding.UTF8);
	}

	// PUT /devices/{host}/netconf/config: the body is what goes inside <config>. It is committed as a confirmed commit; POST .../confirm keeps it.
	private static async Task<IResult> ApplyAsync(string host, DeviceInventory inventory, INetConfClient client, IOptionsMonitor<SampleOptions> options, HttpContext context)
	{
		if (!inventory.TryFind(host, DeviceInventory.DEFAULT_DOMAIN, out InventoryDevice? device, out bool ambiguous))
		{
			return DeviceEndpoints.Unresolved(host, ambiguous);
		}

		using StreamReader reader = new(context.Request.Body, Encoding.UTF8);
		string body = await reader.ReadToEndAsync(context.RequestAborted).ConfigureAwait(false);

		DeviceTarget target = await TargetAsync(device, options.CurrentValue.NetConf, context.RequestAborted).ConfigureAwait(false);
		NetConfResult pending = await client.ApplyConfirmedAsync(target, new NetConfEditRequest { ConfigXml = body }, _confirmTimeout, context.RequestAborted).ConfigureAwait(false);

		// Whoever holds the token can confirm the commit: it goes back to the caller only, and is not logged.
		context.Response.Headers[PERSIST_ID_HEADER] = pending.PersistId;
		return Results.Text($"Committed. The device reverts the change unless POST /devices/{device.Name}/netconf/confirm sends the {PERSIST_ID_HEADER} header within {_confirmTimeout.TotalSeconds:0} seconds.", statusCode: StatusCodes.Status202Accepted);
	}

	// POST /devices/{host}/netconf/confirm, header Persist-Id: the required second call that keeps the change.
	private static async Task<IResult> ConfirmAsync(
		string host,
		[FromHeader(Name = PERSIST_ID_HEADER)] string persistId,
		DeviceInventory inventory,
		INetConfClient client,
		IOptionsMonitor<SampleOptions> options,
		HttpContext context)
	{
		if (!inventory.TryFind(host, DeviceInventory.DEFAULT_DOMAIN, out InventoryDevice? device, out bool ambiguous))
		{
			return DeviceEndpoints.Unresolved(host, ambiguous);
		}

		DeviceTarget target = await TargetAsync(device, options.CurrentValue.NetConf, context.RequestAborted).ConfigureAwait(false);
		_ = await client.ConfirmCommitAsync(target, persistId, cancellationToken: context.RequestAborted).ConfigureAwait(false);

		return Results.NoContent();
	}

	// The files are read for each call, so a renewed certificate is used without a restart.
	private static async Task<DeviceTarget> TargetAsync(InventoryDevice device, NetConfSampleOptions options, CancellationToken cancellationToken)
	{
		string certificate = await File.ReadAllTextAsync(options.ClientCertificatePath, cancellationToken).ConfigureAwait(false);
		string key = await File.ReadAllTextAsync(options.ClientCertificateKeyPath, cancellationToken).ConfigureAwait(false);

		return DeviceInventory.NetConfTargetFor(device, certificate, key);
	}
}
