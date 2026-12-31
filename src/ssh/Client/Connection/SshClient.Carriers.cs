// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Protocol.Transport;

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Client.Connection;

/// <summary>The part of a client that runs on a carrier the server opened.</summary>
/// <remarks>Specification: RFC 4251 section 4.1; RFC 4253 section 7; RFC 8071 section 3.1.</remarks>
internal sealed partial class SshClient : ISshCarrierClient
{
	// Which server this is, is known only from its key. A method that needs the name before that finds no server.
	private const string UNKNOWN_HOST = "unknown.invalid";

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The transport takes the carrier over, and the handshake the transport.")]
	public async ValueTask<ISshServerHandshake> HandshakeAsync(
		ISshCarrier carrier,
		IReadOnlyList<SshConnectionIdentity> servers,
		CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(carrier);

		TimeProvider clock = Clock;
		ILogger? logger = Logger;
		long started = clock.GetTimestamp();
		Activity? span = SshClientTelemetry.StartConnect(overTcp: false);
		SshTransport? transport = null;
		SshClientAudit audit = Audit(clock, logger);

		try
		{
			SshServerMatch match = new(Registrations(servers));
			cancellationToken.ThrowIfCancellationRequested();

			ISshRegistry registry = Required<ISshRegistry>();
			SshClientSettings settings = CurrentSettings();
			SshClientTransportOptions transportOptions =
				TransportOptions(registry, UNKNOWN_HOST, port: 22, match, settings.Limits, clock, logger);
			await audit.OpenedAsync(carrier, cancellationToken).ConfigureAwait(false);
			SshActivityCarrier? activity = settings.Keepalive.Interval is null ? null : new SshActivityCarrier(carrier, clock);

			try
			{
				transport = await SshTransport.ConnectAsync(activity ?? carrier, transportOptions, cancellationToken).ConfigureAwait(false);
			}
			catch (SshException exception) when (match.Refused)
			{
				throw match.Failure(registry, exception);
			}

			// Only a signature shows, before a credential is chosen, that the other end holds the key that chooses it.
			if (!registry.KeyExchanges.TryGet(transport.Algorithms!.KeyExchange, out ISshKeyExchangeAlgorithm? exchanged)
				|| exchanged.ServerProof != SshServerProof.HostSignature)
			{
				throw new SshHostKeyException("The server did not sign the key exchange with its host key.")
				{
					Decision = SshHostKeyDecision.Rejected,
					DisconnectReason = SshDisconnectReason.HostKeyNotVerifiable,
				};
			}

			// A key exchange without a host key asks nobody, so nothing says who this is.
			if (match.Server is not SshConnectionIdentity server)
			{
				throw new SshHostKeyException("The server presented no host key.")
				{
					DisconnectReason = SshDisconnectReason.HostKeyNotVerifiable,
				};
			}

			if (server.ExpectedHostKey is { } expected && !expected.Blob.Span.SequenceEqual(match.Key!.Blob.Span))
			{
				throw new SshHostKeyException("The server presented another host key than the expected one.")
				{
					Decision = SshHostKeyDecision.Changed,
					DisconnectReason = SshDisconnectReason.HostKeyNotVerifiable,
				};
			}

			audit.UserName = server.UserName;
			await audit.ExchangedAsync(transport, Fingerprint(match.Key), cancellationToken).ConfigureAwait(false);

			SshClientExchange exchange = new(transport, activity, match.Key, Trust: null, settings, clock, logger, span, started, audit);

			return new SshServerHandshake(this, server, exchange);
		}
		catch (Exception failure)
		{
			Failed(span, logger, clock, started, failure);
			await audit.FailedAsync(failure).ConfigureAwait(false);

			span?.Dispose();

			if (transport is not null)
			{
				await transport.DisposeAsync().ConfigureAwait(false);
			}

			// The transport closes the carrier it took over, and closing it again does nothing.
			await carrier.DisposeAsync().ConfigureAwait(false);

			throw;
		}
	}

	/// <summary>
	/// Asks the connect middleware about a connection whose server is known by its key and authenticates it; on failure
	/// the connection is closed.
	/// </summary>
	public async ValueTask<ISshConnection> AuthenticateAsync(
		SshConnectionIdentity server,
		SshClientExchange exchange,
		CancellationToken cancellationToken)
	{
		// The span of the connect was started by an earlier call, so what follows is put under it again.
		if (exchange.Span is Activity span)
		{
			Activity.Current = span;
		}

		bool authenticating = false;

		try
		{
			SshClientGate gate = Gate(server, exchange.Audit);
			SshClientSession session =
				Prepare(server, Copy(exchange.Settings.Authentication), exchange.Settings.Limits, exchange.Clock, exchange.Audit, gate);

			// Asked once the server is known by its key and before any credential is sent.
			return await gate.ConnectAsync(
				hop: 0,
				callHome: true,
				token =>
				{
					authenticating = true;

					return CompleteAsync(session, exchange, token);
				},
				cancellationToken).ConfigureAwait(false);
		}
		catch (Exception failure) when (!authenticating)
		{
			// A failed authentication has been told and has closed the transport itself; nothing else has.
			Failed(exchange.Span, exchange.Logger, exchange.Clock, exchange.Started, failure);
			exchange.Span?.Dispose();
			await exchange.Transport.DisposeAsync().ConfigureAwait(false);

			throw;
		}
	}

	// Each entry says by itself whom to trust and what to offer, so that nothing registered with the client is offered to
	// a server that was not named for it.
	private static SshConnectionIdentity[] Registrations(IReadOnlyList<SshConnectionIdentity> servers)
	{
		ArgumentNullException.ThrowIfNull(servers);
		SshConnectionIdentity[] copy = [.. servers];

		foreach (SshConnectionIdentity server in copy)
		{
			Check(server);

			if (server.HostTrust is null || server.Credentials is null)
			{
				throw new ArgumentException("Each server needs a host trust and credentials of its own.", nameof(servers));
			}
		}

		return copy;
	}
}
