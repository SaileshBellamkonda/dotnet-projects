// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Protocol.Packets;

namespace GoldBull.Ssh.Protocol.Transport;

// The service request that follows the first key exchange.
// Specification: RFC 4253 section 10.
public sealed partial class SshTransport
{
	/// <summary>Asks the server for a service. For the client.</summary>
	/// <param name="serviceName">The service.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the server accepted it.</returns>
	/// <exception cref="SshDisconnectedException">Thrown when the connection has ended.</exception>
	/// <exception cref="InvalidOperationException">Thrown on a server.</exception>
	public async ValueTask RequestServiceAsync(string serviceName, CancellationToken cancellationToken = default)
	{
		byte[] request = SshTransportMessages.ServiceRequest(serviceName);

		if (IsServer)
		{
			throw new InvalidOperationException("A client asks for a service; a server accepts it.");
		}

		await SendAsync(new SshMessage(request[0], request.AsMemory(1)), cancellationToken).ConfigureAwait(false);
		SshMessage reply = await ReceiveAsync(cancellationToken).ConfigureAwait(false);

		try
		{
			if (SshTransportMessages.ParseServiceAccept([reply.Number, .. reply.Body.Span]) != serviceName)
			{
				throw Violation("Another service was accepted.");
			}
		}
		catch (SshException exception)
		{
			await EndAsync(exception).ConfigureAwait(false);

			throw Ended();
		}
	}

	/// <summary>Waits for the client's service request and accepts it, or disconnects. For the server.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the accepted service.</returns>
	/// <exception cref="SshDisconnectedException">
	/// Thrown when the connection has ended, also because the service is not provided or not permitted.
	/// </exception>
	/// <exception cref="InvalidOperationException">Thrown on a client.</exception>
	public async ValueTask<string> AcceptServiceAsync(CancellationToken cancellationToken = default)
	{
		if (_options is not SshServerTransportOptions server)
		{
			throw new InvalidOperationException("A server accepts a service; a client asks for it.");
		}

		SshMessage request = await ReceiveAsync(cancellationToken).ConfigureAwait(false);
		string serviceName;

		try
		{
			serviceName = SshTransportMessages.ParseServiceRequest([request.Number, .. request.Body.Span]);
		}
		catch (SshException exception)
		{
			await EndAsync(exception).ConfigureAwait(false);

			throw Ended();
		}

		// Gap TRN-G18.
		if (!IsPermitted(server, serviceName))
		{
			SshTransportLog.ServiceRefused(_options.Logger, ForLog(SshPeerTextKind.ServiceName, serviceName));
			await EndAsync(new SshException("The service is not available.") { DisconnectReason = SshDisconnectReason.ServiceNotAvailable })
				.ConfigureAwait(false);

			throw Ended();
		}

		byte[] accept = SshTransportMessages.ServiceAccept(serviceName);
		await SendAsync(new SshMessage(accept[0], accept.AsMemory(1)), cancellationToken).ConfigureAwait(false);
		SshTransportLog.ServiceAccepted(_options.Logger, ForLog(SshPeerTextKind.ServiceName, serviceName));

		return serviceName;
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The policy is a plug-in, and no answer means no.")]
	private static bool IsPermitted(SshServerTransportOptions server, string serviceName)
	{
		if (!server.Services.Contains(serviceName, StringComparer.Ordinal))
		{
			return false;
		}

		try
		{
			return server.ServicePolicy?.Invoke(serviceName) ?? true;
		}
		catch (Exception)
		{
			return false;
		}
	}
}
