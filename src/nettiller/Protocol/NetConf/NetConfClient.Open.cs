// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <content>Connecting, the probe and the held session.</content>
internal sealed partial class NetConfClient
{
	private const string CALLER_CERTIFICATE_KEY = "netconf.client-certificate";

	private NetConfOptions Options => services.GetRequiredService<IOptionsMonitor<NetConfOptions>>().Get(domain ?? Microsoft.Extensions.Options.Options.DefaultName);

	private IDeviceOperationRunner Runner => domain is null ? services.GetRequiredService<IDeviceOperationRunner>() : services.GetRequiredKeyedService<IDeviceOperationRunner>(domain);

	/// <summary>Makes the request of a lease of its own: no idle session serves it, and its session is not pooled.</summary>
	/// <param name="target">The device.</param>
	/// <returns>The request.</returns>
	internal DeviceEndpointRequest CreateEndpointRequest(DeviceTarget target)
	{
		ArgumentNullException.ThrowIfNull(target);
		if (Options.Tls.ClientCertificateSelector?.Invoke(target) is not { } certificate)
		{
			return new() { Target = target, Descriptor = NetConfDescriptor.Instance, Connect = (context, token) => ConnectAsync(context, clientCertificate: null, token) };
		}

		// The pool, the lockout count and the circuit tell credentials apart by their fingerprint, so the certificate has to be in them: a session of one certificate is never served to a call with another.
		DeviceCredentials identity = new(target.Credentials?.Username)
		{
			Additional = new Dictionary<string, string> { [CALLER_CERTIFICATE_KEY] = certificate.GetCertHashString(HashAlgorithmName.SHA256) },
		};
		return new()
		{
			Target = target with { Credentials = identity },
			Descriptor = NetConfDescriptor.CallerCertificate,
			Connect = (context, token) => ConnectAsync(context, certificate, token),
		};
	}

	/// <inheritdoc/>
	public Task<DeviceProbeResult> ProbeAsync(DeviceTarget target, CancellationToken cancellationToken = default) =>
		Runner.ProbeAsync(CreateEndpointRequest(target), cancellationToken).AsTask();

	/// <inheritdoc/>
	public async Task<INetConfSession> OpenAsync(DeviceTarget target, CancellationToken cancellationToken = default)
	{
		// A held session may take a lock or start a confirmed commit, so its request does not allow reuse and no other caller gets it.
		IDeviceOperationRunner runner = Runner;
		DeviceEndpointLease lease = await runner.OpenEndpointAsync(CreateEndpointRequest(target), cancellationToken).ConfigureAwait(false);
		return new NetConfHeldSession(this, runner, lease);
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The connection owns the session, and the endpoint lease disposes the connection.")]
	private async ValueTask<DeviceEndpointConnection> ConnectAsync(DeviceEndpointConnectContext context, X509Certificate2? clientCertificate, CancellationToken cancellationToken)
	{
		INetConfConnector connector = (domain is null ? null : services.GetKeyedService<INetConfConnector>(domain))
			?? services.GetService<INetConfConnector>()
			?? new NetConfTlsConnector(Options.Tls, clientCertificate);

		Stream stream = await connector.ConnectAsync(context, cancellationToken).ConfigureAwait(false);
		NetConfSession session = await NetConfSession.OpenAsync(stream, Options, context.TimeProvider, cancellationToken).ConfigureAwait(false);
		return new DeviceEndpointConnection(new NetConfConnection(session, context.Logger), session.Capabilities.ToEndpointInfo());
	}
}
