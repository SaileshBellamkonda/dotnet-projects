// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Text;

using GoldBull.NetTiller.Core.Operations;

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>Creates the exchange of one connection; a registration of this delegate replaces the HTTPS exchange, as a test server does.</summary>
/// <param name="options">The options of the credential domain.</param>
/// <param name="time">The clock of the deadlines.</param>
/// <param name="authentication">What authenticates the requests, which the exchange disposes.</param>
/// <returns>The exchange.</returns>
internal delegate IRestConfExchange RestConfExchangeFactory(RestConfOptions options, TimeProvider time, RestConfAuthentication authentication);

/// <summary>The client of a credential domain.</summary>
/// <remarks>
/// The client implements every verb of <see cref="IRestConfClient"/>: the reads and writes of data, YANG Patch, operations, the reading of capabilities, the connection probe, the detection of the device type and the endpoint
/// lease that a caller holds for a batch of requests. The calls go through the device operation runner of the credential domain, so governance, lease slots and transcripts apply to them.
/// </remarks>
/// <param name="services">The services of the host.</param>
/// <param name="domain">The name of the credential domain, or <see langword="null"/> for the default one.</param>
internal sealed partial class RestConfClient(IServiceProvider services, string? domain) : IRestConfClient, IDisposable
{
	private readonly RestConfExchangePool _exchanges = new();

	/// <summary>Creates the endpoint request of a call to a device: the descriptor of the protocol and the step that connects.</summary>
	/// <param name="target">The device.</param>
	/// <param name="describe">Whether the connect step reads what the device reports into the information of the lease; for a lease that the caller holds.</param>
	/// <returns>The request that the operation runner takes.</returns>
	internal DeviceEndpointRequest CreateEndpointRequest(DeviceTarget target, bool describe = false)
	{
		ArgumentNullException.ThrowIfNull(target);
		// Leases are not reused: HTTP connections are pooled inside the handler, and each claim costs a round trip to a shared lease store.
		return new() { Target = WithHintedPort(target), Descriptor = RestConfDescriptor.Instance, Connect = describe ? ConnectAndDescribeAsync : ConnectAsync };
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

	// The lists whose key values are secret: those whose name the payload redaction of the domain lists.
	private RestConfSecretLists Lists => new(services.GetRequiredService<IOptionsMonitor<PayloadRedactionOptions>>().Get(domain ?? Microsoft.Extensions.Options.Options.DefaultName).RedactedNames);

	private IDeviceOperationRunner Runner => domain is null ? services.GetRequiredService<IDeviceOperationRunner>() : services.GetRequiredKeyedService<IDeviceOperationRunner>(domain);

	// The redactor that the runner picks for the protocol.
	private IPayloadRedactor Redactor => services.GetServices<IPayloadRedactor>().FirstOrDefault(redactor => redactor.Handles(RestConfOptions.PROTOCOL_KEY))
		?? (domain is null ? services.GetRequiredService<NameBasedPayloadRedactor>() : services.GetRequiredKeyedService<NameBasedPayloadRedactor>(domain));

#pragma warning disable GBNP0003 // the resolved endpoint of the connect step is experimental
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The connection owns the exchange, and the endpoint lease disposes the connection.")]
	private async ValueTask<DeviceEndpointConnection> ConnectAsync(DeviceEndpointConnectContext context, CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();
		RestConfOptions options = Options;
		ILogger logger = Logger;
		RestConfLog.ConnectionOpening(logger, context.Endpoint.Host, context.Endpoint.Port, options.AuthenticationMode);
		try
		{
			// A host that is not a name or an address could change what the request addresses.
			if (Uri.CheckHostName(context.Endpoint.Host) == UriHostNameType.Unknown)
			{
				throw new DeviceConnectionException("The host of the device is not a host name or an address.");
			}

			string origin = new UriBuilder(Uri.UriSchemeHttps, context.Endpoint.Host, context.Endpoint.Port).Uri.GetLeftPart(UriPartial.Authority);
			if (options.Tls.AllowUntrustedServerCertificate)
			{
				RestConfLog.UntrustedCertificateAccepted(logger, context.Endpoint.Identity);
			}

			IRestConfExchange exchange = TakeExchange(options, origin, context);
			RestConfConnection connection = await RestConfConnection.OpenAsync(exchange, origin, options.RootPath, cancellationToken).ConfigureAwait(false);
			connection.Owner = this;
			connection.Secrets = SecretsOf(context.Credentials);
			connection.Logger = logger;
			RestConfLog.ConnectionOpened(logger, context.Endpoint.Host, context.Endpoint.Port);
			return new DeviceEndpointConnection(connection, new DeviceEndpointInfo());
		}
		catch (NetTillerException ex)
		{
			string outcome = ex.GetType().Name;
			RestConfLog.ConnectFailed(logger, context.Endpoint.Host, context.Endpoint.Port, outcome);
			throw;
		}
	}
#pragma warning restore GBNP0003

	// What the failures of a connection mask in the texts of the device.
	private Func<IReadOnlyList<string>, SecretMasker> SecretsOf(DeviceCredentials credentials) => request =>
	{
		NetTillerOptions common = services.GetRequiredService<IOptionsMonitor<NetTillerOptions>>().Get(domain ?? Microsoft.Extensions.Options.Options.DefaultName);
		IEnumerable<ISecretsContributor> contributors = domain is null ? services.GetServices<ISecretsContributor>() : services.GetKeyedServices<ISecretsContributor>(domain);
		return SecretMasker.ForCredentialDomain(common, [.. contributors, new CallSecrets(credentials, request)]);
	};

	// The exchange of the credential and the address. What cannot be authenticated fails here, before the device is connected.
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The exchange owns the authentication once it is made; before that the finally block disposes it.")]
	private IRestConfExchange TakeExchange(RestConfOptions options, string origin, DeviceEndpointConnectContext context)
	{
		RestConfAuthentication authentication = RestConfAuthentication.Create(options.AuthenticationMode, context.Credentials);
		bool owned = false;
		try
		{
			return _exchanges.Take(new(RestConfCredentialKey.Of(context.Credentials), origin, options), context.TimeProvider, () =>
			{
				IRestConfExchange made = services.GetService<RestConfExchangeFactory>() is { } factory
					? factory(options, context.TimeProvider, authentication)
					: new RestConfHttpExchange(options, context.TimeProvider, authentication);
				owned = true;
				return made;
			});
		}
		finally
		{
			// An exchange that exists has one of its own.
			if (!owned)
			{
				authentication.Dispose();
			}
		}
	}

	/// <summary>Disposes the exchanges that are kept; what is in use is disposed when its connection is.</summary>
	public void Dispose() => _exchanges.Dispose();

	// The secrets of one call, which the options of the domain need not hold.
	private sealed class CallSecrets(DeviceCredentials credentials, IReadOnlyList<string> request) : ISecretsContributor
	{
		public IEnumerable<string?> GetSecrets()
		{
			return
			[
				credentials.Password, credentials.PrivilegedModeSecret, credentials.PrivateKey, credentials.PrivateKeyPassphrase, credentials.Token,
				credentials.ClientCertificatePem, credentials.ClientCertificateKeyPem, .. credentials.Additional?.Values ?? [],

				// The form in which the pair travels in basic authentication (RFC 7617 section 2).
				credentials.Username is { Length: > 0 } user && credentials.Password is { Length: > 0 } password ? Convert.ToBase64String(Encoding.UTF8.GetBytes($"{user}:{password}")) : null,
				.. request,
			];
		}
	}
}
