// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

using GoldBull.NetTiller.Core.Operations;

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>Creates the exchange of one connection; a registration of this delegate replaces the HTTPS exchange, as a test server does.</summary>
/// <param name="options">The options of the credential domain.</param>
/// <param name="time">The clock of the deadlines.</param>
/// <returns>The exchange.</returns>
internal delegate IRestConfExchange RestConfExchangeFactory(RestConfOptions options, TimeProvider time);

/// <summary>The client of a credential domain.</summary>
/// <remarks>YANG Patch, operations, capabilities, probing, detection and leases are not implemented yet.</remarks>
/// <param name="services">The services of the host.</param>
/// <param name="domain">The name of the credential domain, or <see langword="null"/> for the default one.</param>
internal sealed partial class RestConfClient(IServiceProvider services, string? domain) : IRestConfClient
{
	/// <inheritdoc/>
	public Task<RestConfResponse> PatchEditsAsync(DeviceTarget target, RestConfRequest request, CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<RestConfResponse> InvokeOperationAsync(DeviceTarget target, RestConfRequest request, CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<RestConfCapabilities> GetCapabilitiesAsync(DeviceTarget target, CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<DeviceProbeResult> ProbeAsync(DeviceTarget target, CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<DeviceTypeDetectionResult> DetectDeviceTypeAsync(DeviceTarget target, CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<DeviceEndpointLease> OpenAsync(DeviceTarget target, CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <summary>Creates the endpoint request of a call to a device: the descriptor of the protocol and the step that connects.</summary>
	/// <param name="target">The device.</param>
	/// <returns>The request that the operation runner takes.</returns>
	internal DeviceEndpointRequest CreateEndpointRequest(DeviceTarget target)
	{
		ArgumentNullException.ThrowIfNull(target);
		return new() { Target = target, Descriptor = RestConfDescriptor.Instance, Connect = ConnectAsync };
	}

	// The path and query of the resource that a request names.
	private static string Resource(RestConfConnection connection, RestConfRequest request, HttpMethod method) =>
		RestConfResourcePath.Under(connection.RootPath, request.Datastore, request.Path) + request.Query?.ToQueryString(method, request.Path.Length == 0);

	private static Dictionary<string, string> Headers(RestConfRequest request, RestConfEncoding encoding, RestConfPayload? body)
	{
		Dictionary<string, string> headers = new(StringComparer.OrdinalIgnoreCase) { ["Accept"] = RestConfMediaTypes.Accept(encoding) };
		if (body is not null)
		{
			headers["Content-Type"] = RestConfMediaTypes.For(body.Encoding);
		}

		if (request.IfMatch is { } tag)
		{
			headers["If-Match"] = tag;
		}

		if (request.IfUnmodifiedSince is { } since)
		{
			headers["If-Unmodified-Since"] = since.ToString("r", CultureInfo.InvariantCulture);
		}

		return headers;
	}

	private static RestConfResponse Response(RestConfMessage answer, bool found, RestConfPayload? payload) => new()
	{
		StatusCode = answer.StatusCode,
		Found = found,
		Payload = payload,
		ETag = answer.Headers.GetValueOrDefault("ETag"),
		LastModified = DateTimeOffset.TryParse(answer.Headers.GetValueOrDefault("Last-Modified"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out DateTimeOffset modified) ? modified : null,
		Location = answer.Headers.GetValueOrDefault("Location"),
	};

	private RestConfOptions Options => services.GetRequiredService<IOptionsMonitor<RestConfOptions>>().Get(domain ?? Microsoft.Extensions.Options.Options.DefaultName);

	private IDeviceOperationRunner Runner => domain is null ? services.GetRequiredService<IDeviceOperationRunner>() : services.GetRequiredKeyedService<IDeviceOperationRunner>(domain);

	// The redactor that the runner picks for the protocol.
	private IPayloadRedactor Redactor => services.GetServices<IPayloadRedactor>().FirstOrDefault(redactor => redactor.Handles(RestConfOptions.PROTOCOL_KEY))
		?? (domain is null ? services.GetRequiredService<NameBasedPayloadRedactor>() : services.GetRequiredKeyedService<NameBasedPayloadRedactor>(domain));

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The connection owns the exchange, and the endpoint lease disposes the connection.")]
	private ValueTask<DeviceEndpointConnection> ConnectAsync(DeviceEndpointConnectContext context, CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();
		RestConfOptions options = Options;
		if (options.RootPath is not { } rootPath)
		{
			throw new DeviceProtocolException("RestConfOptions.RootPath is not set, and the root of the device is not discovered yet.");
		}

		// A host that is not a name or an address could change what the request addresses.
		if (Uri.CheckHostName(context.Endpoint.Host) == UriHostNameType.Unknown)
		{
			throw new DeviceConnectionException("The host of the device is not a host name or an address.");
		}

		string origin = new UriBuilder(Uri.UriSchemeHttps, context.Endpoint.Host, context.Endpoint.Port).Uri.GetLeftPart(UriPartial.Authority);
		IRestConfExchange exchange = services.GetService<RestConfExchangeFactory>() is { } factory
			? factory(options, context.TimeProvider)
			: new RestConfHttpExchange(options, context.TimeProvider);
		return ValueTask.FromResult(new DeviceEndpointConnection(new RestConfConnection(exchange, origin, rootPath), new DeviceEndpointInfo()));
	}
}
