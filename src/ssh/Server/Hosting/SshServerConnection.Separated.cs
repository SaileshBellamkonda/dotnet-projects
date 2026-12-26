// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Runtime.Versioning;
using System.Text;

using GoldBull.Ssh.Protocol.Transport;
using GoldBull.Ssh.Server.Authority;
using GoldBull.Ssh.Server.Separation;
using GoldBull.Ssh.Server.Separation.Dispatch;
using GoldBull.Ssh.Server.Separation.Launch;
using GoldBull.Ssh.Server.Separation.Protocol;

namespace GoldBull.Ssh.Server.Hosting;

// A connection whose network side runs in a process of its own: this process starts it, gives it the client and serves as
// its monitor. Nothing here reads a packet of the client.
// Specification: none (GoldBull design).
internal sealed partial class SshServerConnection
{
	/// <summary>Gets the identification string of the server, which a network process sends as it is.</summary>
	private static byte[] ServerIdentification()
	{
		Version? version = typeof(SshTransport).Assembly.GetName().Version;

		return Encoding.ASCII.GetBytes($"SSH-2.0-GoldBull_{version?.Major}.{version?.Minor}");
	}

	// Why the connection ended: the monitor's own reason, or else what the network process said, which is only reported.
	private async Task<(SshDisconnectReason? Reason, bool Reported)> ServeSeparatedAsync(
		ISshCarrier carrier,
		ISshServerAuthority authority,
		SshServerSeparationOptions separation,
		SshUnauthenticatedSlots.Slot slot,
		SshServerOperation accepting)
	{
		if (!OperatingSystem.IsLinux())
		{
			throw new PlatformNotSupportedException("A separated server runs on Linux only.");
		}

		// The accepted socket is handed over; anything else, and what has layers on it, is relayed.
		SshCarrierRelay? relay = carrier is SshTcpServerListener.SshTcpCarrier && _settings.CarrierLayers.Count == 0
			? null
			: SshCarrierRelay.Start(carrier);

		try
		{
			SshNetworkCommand command = separation.Command ?? SshNetworkCommand.Current();
			IReadOnlyList<string> arguments = SshNetworkArguments.Compose(command, SshNetworkArguments.SERVE, _settings.ServerName);
			SshNetworkProcess process = await (relay is null
				? SshNetworkLauncher.StartAsync(command.Path, arguments, ((SshTcpServerListener.SshTcpCarrier)carrier).Socket)
				: SshNetworkLauncher.StartWithDescriptorAsync(command.Path, arguments, relay.Descriptor)).ConfigureAwait(false);

			await using (process.ConfigureAwait(false))
			{
				return await MonitorAsync(process, authority, separation.StartTimeout, slot, accepting).ConfigureAwait(false);
			}
		}
		finally
		{
			if (relay is not null)
			{
				await relay.DisposeAsync().ConfigureAwait(false);
			}
		}
	}

	[SupportedOSPlatform("linux")]
	[SuppressMessage("Reliability", "CA2025:Ensure tasks using IDisposable instances complete", Justification = "A stop after the dispatcher is gone is caught.")]
	private async Task<(SshDisconnectReason? Reason, bool Reported)> MonitorAsync(
		SshNetworkProcess process,
		ISshServerAuthority authority,
		TimeSpan startTimeout,
		SshUnauthenticatedSlots.Slot slot,
		SshServerOperation accepting)
	{
		SshMonitorStateMachine states = new(_settings.TimeProvider);
		SshMonitorGate gate = new(states, Audit, _settings.Guard, RemoteEndPoint, process.Kill);
		byte[] identification = ServerIdentification();

		using (CancellationTokenSource bound = CancellationTokenSource.CreateLinkedTokenSource(_abort.Token))
		{
			bound.CancelAfter(startTimeout);
			await SshServerHandshake.AcceptAsync(gate, process.Channel, _settings.Manifest, identification, bound.Token)
				.ConfigureAwait(false);
			await SshServerHandshake.SettleAsync(process.Channel, Told(authority), bound.Token).ConfigureAwait(false);
		}

		using SshMonitorDispatcher dispatcher = new(
			process.Channel,
			states,
			gate,
			authority,
			identification,
			_settings.Limits.HandshakeTimeout,
			_settings.TimeProvider,
			this)
		{
			LoggedIn = user =>
			{
				slot.Dispose();
				accepting.Succeed();
				SshServerLog.Authenticated(_settings.Logger, _settings.Redactors, Id, ForLog(user.UserName), string.Join(',', user.Methods));
			},
		};

		// A disconnect of the server, a stop included, reaches the client through the network process.
		using (_abort.Token.Register(() => _ = StopAsync(dispatcher)))
		{
			await dispatcher.RunAsync(CancellationToken.None).ConfigureAwait(false);
		}

		return dispatcher.Reason is SshDisconnectReason own ? (own, false) : (dispatcher.EndedBy, dispatcher.EndedBy is not null);
	}

	private async Task StopAsync(SshMonitorDispatcher dispatcher)
	{
		(SshDisconnectReason Reason, string? Description)? asked;

		lock (_gate)
		{
			asked = _disconnect;
		}

		try
		{
			await dispatcher.StopAsync(asked?.Reason ?? SshDisconnectReason.ByApplication, asked?.Description).ConfigureAwait(false);
		}
		catch (ObjectDisposedException)
		{
			// The connection has ended.
		}
	}

	private SshMonitorSettings Told(ISshServerAuthority authority)
	{
		IPEndPoint? remote = RemoteEndPoint as IPEndPoint;
		IPEndPoint? local = LocalEndPoint as IPEndPoint;

		return new SshMonitorSettings
		{
			ConnectionId = Id,
			Banner = _settings.Banner,
			RemoteAddress = remote?.Address.ToString() ?? "",
			RemotePort = (ushort)(remote?.Port ?? 0),
			LocalAddress = local?.Address.ToString() ?? "",
			LocalPort = (ushort)(local?.Port ?? 0),
			HostKeys = [.. authority.HostPublicKeys.Select(static key => key.Blob.ToArray())],
			RunsCommands = _settings.RunsCommands,
			RunsShell = _settings.RunsShell,
			Limits = _settings.Limits,
		};
	}
}
