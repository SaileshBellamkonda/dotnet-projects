// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net;
using System.Text;

using GoldBull.Ssh.Protocol.Transport;
using GoldBull.Ssh.Server.Authority;
using GoldBull.Ssh.Server.Separation;
using GoldBull.Ssh.Server.Separation.Dispatch;
using GoldBull.Ssh.Server.Separation.FrontEnd;
using GoldBull.Ssh.Server.Separation.Launch;
using GoldBull.Ssh.Server.Separation.Protocol;

namespace GoldBull.Ssh.Server.Hosting;

// A connection whose network side runs in a process of its own: this process starts it, gives it the client and serves as
// its monitor. Nothing here reads a packet of the client.
// Specification: none (GoldBull design).
internal sealed partial class SshServerConnection
{
	// The record of a network process that did not do its work; the channel to it says nothing about why.
	private const string PROCESS_ENDED = "network-process-ended";
	private const string PROCESS_FAILED = "network-process-failed";

	/// <summary>Gets the count of the network processes that run for the server of this connection.</summary>
	public SshNetworkProcessLimit NetworkProcesses { get; init; } = new();

	// The network process has the same handshake limit and tells the client why it ends; the monitor ends one that does not.
	private static TimeSpan WithGrace(TimeSpan limit)
	{
		// A timer takes no more.
		TimeSpan longest = TimeSpan.FromMilliseconds(uint.MaxValue - 1);
		TimeSpan grace = TimeSpan.FromSeconds(5);

		return limit < longest - grace ? limit + grace : longest;
	}

	/// <summary>Gets the identification string of the server, which a network process sends as it is.</summary>
	private static byte[] ServerIdentification()
	{
		Version? version = typeof(SshTransport).Assembly.GetName().Version;

		return Encoding.ASCII.GetBytes($"SSH-2.0-GoldBull_{version?.Major}.{version?.Minor}");
	}

	// Why the connection ended: the monitor's own reason, or else what the network process said, which is only reported.
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The relay is disposed when the serving ends.")]
	private async Task<(SshDisconnectReason? Reason, bool Reported)> ServeSeparatedAsync(
		ISshCarrier carrier,
		ISshServerAuthority authority,
		SshServerSeparationOptions separation,
		SshUnauthenticatedSlots.Slot slot,
		SshServerOperation accepting)
	{
		if (!OperatingSystem.IsLinux() && !OperatingSystem.IsWindows())
		{
			throw new PlatformNotSupportedException("A separated server runs on Linux and Windows.");
		}

		// Over the limit the connection is closed: it is never served in this process instead.
		if (!NetworkProcesses.TryTake(separation.MaximumProcesses))
		{
			SshServerLog.NetworkProcessLimitReached(_settings.Logger, Id, separation.MaximumProcesses);
			SshServerTelemetry.CountRefused(SshDisconnectReason.TooManyConnections);
			accepting.Refuse(SshDisconnectReason.TooManyConnections);

			return (SshDisconnectReason.TooManyConnections, false);
		}

		// The accepted socket is handed over; anything else, and what has layers on it, is relayed.
		SshCarrierRelay? relay = null;

		try
		{
			// A layered carrier is not the socket under it, and a layer may hide that it is one.
			ISshSocketCarrier? handed = _settings.CarrierLayers.Count == 0 ? carrier as ISshSocketCarrier : null;
			// A feed pipe of Windows is handed over as it is, without having been used here.
			SshFrontEndPipeCarrier? piped = OperatingSystem.IsWindows() && _settings.CarrierLayers.Count == 0 ? carrier as SshFrontEndPipeCarrier : null;

			if (handed is null && piped is null)
			{
				relay = OperatingSystem.IsWindows() ? await SshCarrierRelay.StartPipeAsync(carrier, _abort.Token).ConfigureAwait(false)
					: OperatingSystem.IsLinux() ? SshCarrierRelay.Start(carrier)
					: null;
			}

			// The system says who the front end is; what it says of the client arrives through the network process.
			if (carrier is ISshFrontEndCarrier fed)
			{
				await RecordFrontEndAsync(fed.FrontEndUser).ConfigureAwait(false);
			}

			SshNetworkCommand command = separation.Command ?? SshNetworkCommand.Current();
			string mode = _settings.RunsAsAccount ? SshNetworkArguments.SERVE_ACCOUNTS : SshNetworkArguments.SERVE;
			SshNetworkProcess process;

			if (OperatingSystem.IsWindows())
			{
				bool restricted = !separation.KeepsIdentity;
				process = await SshWindowsNetworkLauncher.StartAsync(
					command.Path,
					SshNetworkArguments.Compose(command, mode, _settings.ServerName, account: null, restricted),
					restricted,
					relay is not null ? new SshWindowsClient(Socket: null, relay.Pipe)
						: piped is not null ? new SshWindowsClient(Socket: null, piped.Detach())
						: new SshWindowsClient(handed!.Socket, Pipe: null),
					_abort.Token).ConfigureAwait(false);
			}
			else if (OperatingSystem.IsLinux())
			{
				IReadOnlyList<string> arguments = SshNetworkArguments.Compose(command, mode, _settings.ServerName, SshLinuxAccount.Of(separation));
				process = await (relay is null
					? SshNetworkLauncher.StartAsync(command.Path, arguments, handed!.Socket)
					: SshNetworkLauncher.StartWithDescriptorAsync(command.Path, arguments, relay.Descriptor)).ConfigureAwait(false);
			}
			else
			{
				throw new PlatformNotSupportedException("A separated server runs on Linux and Windows.");
			}

			await using (process.ConfigureAwait(false))
			{
				return await MonitorAsync(process, authority, separation.StartTimeout, carrier is ISshFrontEndCarrier, slot, accepting).ConfigureAwait(false);
			}
		}
		catch (Exception exception) when (!_abort.IsCancellationRequested)
		{
			await RecordProcessAsync(PROCESS_FAILED, "error", SshServerTelemetry.ErrorType(exception)).ConfigureAwait(false);

			throw;
		}
		finally
		{
			if (relay is not null)
			{
				await relay.DisposeAsync().ConfigureAwait(false);
			}

			// After the process is reaped, so that the count never says fewer than run.
			NetworkProcesses.Give();
		}
	}

	private async Task RecordFrontEndAsync(string user) =>
		_ = await Audit.RecordAsync(
			new SshAuditEvent
			{
				Type = SshAuditEventTypes.CONNECTION,
				Time = default,
				Outcome = SshAuditOutcome.Success,
				Action = "front-end",
				Properties = new Dictionary<string, string>(StringComparer.Ordinal) { ["frontEndUserId"] = user },
			},
			_abort.Token).ConfigureAwait(false);

	// A sink that fails or hangs holds the end of the connection only so long.
	private async Task RecordProcessAsync(string action, string name, string? value)
	{
		Task recording = Audit.RecordAsync(
			new SshAuditEvent
			{
				Type = SshAuditEventTypes.CONNECTION,
				Time = default,
				Outcome = SshAuditOutcome.Failure,
				Action = action,
				Properties = value is null
					? ReadOnlyDictionary<string, string>.Empty
					: new Dictionary<string, string>(StringComparer.Ordinal) { [name] = value },
			},
			CancellationToken.None).AsTask();
		await recording.WaitAsync(Grace, _settings.TimeProvider).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
	}

	// A process says that it leaves; one that only stops talking has crashed or was killed.
	private async Task RecordAbnormalEndAsync(SshNetworkProcess process)
	{
		int? exitCode = null;

		try
		{
			// The channel ends a moment before the process does.
			exitCode = await process.Exited.WaitAsync(Grace).ConfigureAwait(false);
		}
		catch (TimeoutException)
		{
			// It closed the channel and runs on; disposing it kills it.
		}

		SshServerLog.NetworkProcessEnded(_settings.Logger, Id, exitCode);
		await RecordProcessAsync(PROCESS_ENDED, "exit", exitCode?.ToString(CultureInfo.InvariantCulture)).ConfigureAwait(false);
	}

	[SuppressMessage("Reliability", "CA2025:Ensure tasks using IDisposable instances complete", Justification = "A stop after the dispatcher is gone is caught.")]
	private async Task<(SshDisconnectReason? Reason, bool Reported)> MonitorAsync(
		SshNetworkProcess process,
		ISshServerAuthority authority,
		TimeSpan startTimeout,
		bool frontEnd,
		SshUnauthenticatedSlots.Slot slot,
		SshServerOperation accepting)
	{
		SshMonitorStateMachine states = new(_settings.TimeProvider);
		SshMonitorGate gate = new(states, Audit, _settings.Guard, RemoteEndPoint, process.Kill);
		byte[] identification = ServerIdentification();

		using (CancellationTokenSource bound = CancellationTokenSource.CreateLinkedTokenSource(_abort.Token))
		{
			bound.CancelAfter(startTimeout);
			try
			{
				await SshServerHandshake.AcceptAsync(gate, process.Channel, _settings.Manifest, identification, bound.Token)
					.ConfigureAwait(false);
			}
			catch (InvalidOperationException exception)
			{
				if (await process.RefusedIdentityAsync(Grace).ConfigureAwait(false))
				{
					throw new SshNetworkIdentityException("The network process could not take the identity of the service account.", exception);
				}

				throw;
			}
			await SshServerHandshake.SettleAsync(process.Channel, Told(authority, frontEnd), bound.Token).ConfigureAwait(false);
		}

		using SshMonitorDispatcher dispatcher = new(
			process.Channel,
			states,
			gate,
			authority,
			identification,
			WithGrace(_settings.Limits.HandshakeTimeout),
			_settings.TimeProvider,
			this)
		{
			Kill = process.Kill,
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

		// Without effect where the client logged in, which succeeded the accept.
		accepting.Fail(new SshDisconnectedException("The client left before it authenticated.")
		{
			DisconnectReason = dispatcher.Reason ?? dispatcher.EndedBy ?? SshDisconnectReason.ConnectionLost,
		});

		if (!dispatcher.Left && dispatcher.Reason is null && !_abort.IsCancellationRequested)
		{
			await RecordAbnormalEndAsync(process).ConfigureAwait(false);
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

	private SshMonitorSettings Told(ISshServerAuthority authority, bool frontEnd)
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
			FrontEnd = frontEnd,
			Limits = _settings.Limits,
		};
	}
}
