// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Net;

using GoldBull.Ssh.Server.Authority;
using GoldBull.Ssh.Server.Defence;
using GoldBull.Ssh.Server.Hosting;
using GoldBull.Ssh.Server.Separation.FrontEnd;
using GoldBull.Ssh.Server.Separation.Protocol;
using GoldBull.Ssh.Server.Separation.Remote;

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Server.Separation;

/// <summary>
/// What a network process does for its one connection: the server's own connection code, with the monitor as its authority.
/// </summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal static class SshNetworkServe
{
	/// <summary>Serves the client that was handed to this process until the connection has ended.</summary>
	/// <param name="channel">The channel to the monitor, which welcomed this process.</param>
	/// <param name="provider">The services of this process.</param>
	/// <param name="serverName">The name of the server, or <see langword="null"/> for the unnamed one.</param>
	/// <param name="accounts">Whether the server has operating system accounts.</param>
	/// <param name="takeClient">Makes the carrier of the client from the addresses the monitor gave.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that completes when the connection is over.</returns>
	/// <exception cref="SshException">Thrown when the monitor does not send what the connection needs.</exception>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The carrier owns the socket, and the connection the carrier.")]
	public static async Task RunAsync(
		Stream channel,
		IServiceProvider provider,
		string? serverName,
		bool accounts,
		Func<EndPoint?, EndPoint?, ISshCarrier> takeClient,
		CancellationToken cancellationToken = default)
	{
		if (await SshMonitorCodec.ReadAsync(channel, SshMonitorSender.Monitor, cancellationToken).ConfigureAwait(false) is not SshMonitorSettings told)
		{
			throw new SshException("The monitor did not say what to serve.") { DisconnectReason = SshDisconnectReason.ProtocolError };
		}

		ISshCarrier carrier = takeClient(EndPoint(told.RemoteAddress, told.RemotePort), EndPoint(told.LocalAddress, told.LocalPort));
		SshRemoteAuthority authority = new(channel, told);

		using ActivityListener telemetry = SshNetworkTelemetry.Forward(authority.Measured);

		try
		{
			using CancellationTokenSource reading = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
			// What the server runs as is the monitor's to say, whatever this process registered.
			SshServerSettings settings = Settings(provider, serverName, told, authority) with { RunsAsAccount = accounts };
			SshServerConnection connection = new(
				settings,
				carrier.RemoteEndPoint,
				new SshRefusalRecords(recorder: null, settings.TimeProvider, settings.Logger))
			{
				Id = told.ConnectionId,
				Detached = new SshServerDetachedSessions(static () => false),
				Retain = static () => new Kept(),
			};
			authority.Disconnected = (reason, description) => _ = connection.DisconnectAsync(reason, description);
			authority.Requested = connection.SendGlobalRequestAsync;
			authority.Held = connection.HoldIdle;
			Task link = authority.RunAsync(reading.Token);
			// A monitor that is gone leaves nothing to serve the client with.
			_ = link.ContinueWith(
				ended => connection.DisconnectAsync(SshDisconnectReason.ByApplication, description: null),
				CancellationToken.None,
				TaskContinuationOptions.ExecuteSynchronously,
				TaskScheduler.Default);

			// The header is ahead of everything of the client, and the handshake limit of the server bounds it.
			if (told.FrontEnd)
			{
				using CancellationTokenSource header = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
				header.CancelAfter(told.Limits.HandshakeTimeout);

				if (await SshFrontEndHeader.ReadAsync(carrier.Stream, header.Token).ConfigureAwait(false) is { } client)
				{
					await authority.ReportClientAsync(client, cancellationToken).ConfigureAwait(false);
				}
			}

			await authority.PrepareOfferAsync(cancellationToken).ConfigureAwait(false);

			// The place among the unauthenticated is kept by the monitor.
			SshUnauthenticatedSlots slots = new(new SshServerDefenceOptions(), settings.TimeProvider);
			_ = slots.TryTake(remoteEndPoint: null, out SshUnauthenticatedSlots.Slot? slot);
			await connection.RunAsync(carrier, slot!).ConfigureAwait(false);

			if (connection.IsTransportLost)
			{
				await authority.ReportLossAsync(cancellationToken).AsTask().ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
			}

			await authority.LeaveAsync(connection.EndedBy, cancellationToken).AsTask().ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
			await reading.CancelAsync().ConfigureAwait(false);
			await link.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
		}
		finally
		{
			authority.CloseLink();
			await carrier.DisposeAsync().ConfigureAwait(false);
		}
	}

	// What this process runs with: the handlers of its own registration, the limits of the monitor, and nothing that holds a
	// secret, decides or records.
	private static SshServerSettings Settings(IServiceProvider provider, string? serverName, SshMonitorSettings told, SshRemoteAuthority authority)
	{
		SshServerSettings own = SshServerSettings.Resolve(provider, serverName);

		return own with
		{
			Limits = told.Limits,
			ApprovalTimeout = told.ApprovalTimeout,
			Authorities = new Held(authority),
			Audit = null,
			Recorder = null,
			Middleware = null,
			HostKeys = [],
			HostKeyProviders = [],
			CarrierLayers = [],
			LayersBeforeTheClientIsKnown = 0,
			Separation = null,
			Addresses = new SshAddressLists(new SshServerDefenceOptions()),
			Admission = new SshServerAdmission([], own.Guard, told.Limits.HandshakeTimeout, own.TimeProvider, own.Logger),
			RunsCommands = told.RunsCommands,
			RunsShell = told.RunsShell,
		};
	}

	private static IPEndPoint? EndPoint(string address, ushort port) =>
		IPAddress.TryParse(address, out IPAddress? parsed) ? new IPEndPoint(parsed, port) : null;

	private sealed class Held(SshRemoteAuthority authority) : ISshServerAuthorityFactory
	{
		public ValueTask<ISshServerAuthority> CreateAsync(
			SshServerConnection connection,
			EndPoint? reportedRemoteEndPoint,
			Func<ValueTask> unusableKeys,
			CancellationToken cancellationToken = default) => ValueTask.FromResult<ISshServerAuthority>(authority);
	}

	// No configuration of a network process is replaced while it runs.
	private sealed class Kept : IAsyncDisposable
	{
		public ValueTask DisposeAsync() => ValueTask.CompletedTask;
	}
}
