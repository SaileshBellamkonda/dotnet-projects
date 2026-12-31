// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Sockets;
using System.Runtime.Versioning;

using GoldBull.Ssh.Protocol.Packets;
using GoldBull.Ssh.Protocol.Transport;
using GoldBull.Ssh.Server.Defence;
using GoldBull.Ssh.Server.Separation;
using GoldBull.Ssh.Server.Separation.FrontEnd;
using GoldBull.Ssh.Server.Separation.Launch;
using GoldBull.Ssh.Server.Separation.UserProcess;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Server.Hosting;

/// <summary>
/// One server: it accepts connections from its listener while it runs, keeps the open ones and ends them when it stops.
/// </summary>
/// <remarks>
/// <para>
/// A failed accept is logged and tried again after a growing wait. Above the number of unauthenticated connections a
/// carrier is closed with nothing sent on it.
/// </para>
/// <para>
/// A connection keeps the configuration it was accepted with. A replaced configuration is disposed once no connection
/// has it; the one the server started with belongs to the container of the host.
/// </para>
/// <para>
/// Specification: RFC 4251 section 9.3.5; RFC 4253 section 11.1.
/// </para>
/// </remarks>
internal sealed class SshServerService(IServiceProvider services, string? name) : IHostedService, ISshServerConnections, ISshServerSessionOutput, ISshCarrierServer, ISshCarrierRelay, ISshServerControl, IAsyncDisposable
{
	private readonly ConcurrentDictionary<string, SshServerConnection> _connections = new(StringComparer.Ordinal);
	private Run? _run;

	// Tells a server that has stopped from one that was never started, which have no run alike.
	private volatile bool _stopped;
	private SshServerDetachedSessions? _detached;

	private static TimeSpan FirstDelay => TimeSpan.FromMilliseconds(5);

	private static TimeSpan LongestDelay => TimeSpan.FromSeconds(1);

	// How long a stop waits for connections that were told to end.
	private static TimeSpan Grace => TimeSpan.FromSeconds(30);

	// How long past the drain a stop waits for the listener.
	private static TimeSpan ListenerGrace => TimeSpan.FromSeconds(1);

	public async Task StartAsync(CancellationToken cancellationToken)
	{
		// Getting the options validates them, also where no host did it before.
		_ = services.GetRequiredService<IOptionsMonitor<SshServerStartupOptions>>().Get(name ?? Options.DefaultName);

		if (_run is not null)
		{
			return;
		}

		SshServerSettings settings = SshServerSettings.Resolve(services, name);

		// What would refuse every connection fails the start.
		settings.TransportOptions(await settings.GetHostKeysAsync(cancellationToken).ConfigureAwait(false)).Validate();
		await CheckNetworkProcessAsync(services, settings, cancellationToken).ConfigureAwait(false);

		ISshServerListener listener = await settings.Listener.ListenAsync(cancellationToken).ConfigureAwait(false);
		Run run = new(settings, listener);
		_stopped = false;
		_run = run;
		SshServerLog.Listening(settings.Logger, listener.LocalEndPoint?.ToString());
		run.Accepting = Task.Run(() => AcceptAsync(run), CancellationToken.None);
	}

	public async Task StopAsync(CancellationToken cancellationToken)
	{
		if (_run is not { } run)
		{
			return;
		}

		// Every caller's token can cut the drain short, a later one's too.
		using CancellationTokenRegistration registration = cancellationToken.UnsafeRegister(
			static state => _ = ((CancellationTokenSource)state!).CancelAsync(), run.Drain);

		await run.Stop(() => StopAsync(run)).ConfigureAwait(false);
	}

	public async ValueTask DisposeAsync() => await StopAsync(new CancellationToken(canceled: true)).ConfigureAwait(false);

	public async ValueTask<ISshPreparedConfiguration> PrepareAsync(IServiceProvider configuration, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(configuration);
		bool prepared = false;

		try
		{
			// What the start of a host does, in its order.
			configuration.GetService<IStartupValidator>()?.Validate();

			foreach (IHostedLifecycleService check in configuration.GetServices<IHostedService>().OfType<IHostedLifecycleService>())
			{
				await check.StartingAsync(cancellationToken).ConfigureAwait(false);
			}

			_ = configuration.GetRequiredService<IOptionsMonitor<SshServerStartupOptions>>().Get(name ?? Options.DefaultName);
			Run? run = _run;

			// The start reads the host's setup, so a configuration accepted before it would be lost.
			if (run is null && !_stopped)
			{
				throw new InvalidOperationException("The server has not started.");
			}

			if (run is null or { Draining: true } or { Stopping.IsCancellationRequested: true })
			{
				throw new InvalidOperationException("The server drains or stops.");
			}

			SshServerSettings settings = SshServerSettings.Resolve(configuration, name, run.Current.Settings.BuiltInGuard);
			RefuseModeChange(run.Current.Settings, settings);
			settings.TransportOptions(await settings.GetHostKeysAsync(cancellationToken).ConfigureAwait(false)).Validate();
			await CheckNetworkProcessAsync(configuration, settings, cancellationToken).ConfigureAwait(false);
			prepared = true;

			return new Prepared(run, new Configuration(settings, configuration));
		}
		finally
		{
			if (!prepared)
			{
				await CloseConfigurationAsync(configuration).ConfigureAwait(false);
			}
		}
	}

	public Task DrainAsync(CancellationToken deadline)
	{
		if (_run is not { } run)
		{
			return Task.CompletedTask;
		}

		run.Draining = true;

		// Before the listener closes, so that from here on none of these starts a session; the stop sees to later ones.
		foreach (SshServerConnection connection in _connections.Values)
		{
			connection.Drain();
		}

		return StopAsync(deadline);
	}

	public async ValueTask<ISshConnection> ServeAsync(ISshCarrier carrier, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(carrier);

		if (cancellationToken.IsCancellationRequested || _run is not { Stopping.IsCancellationRequested: false } run)
		{
			await carrier.DisposeAsync().ConfigureAwait(false);
			cancellationToken.ThrowIfCancellationRequested();

			throw new InvalidOperationException("The server is not running.");
		}

		// The connection protocol of a separated server runs in another process. What stands for it here needs that process
		// to be handed the socket: any other carrier would be read by code of this process until the connection ends.
		if (run.Current.Settings.Separation is not null && carrier is not ISshSocketCarrier { Socket.SocketType: SocketType.Stream })
		{
			await carrier.DisposeAsync().ConfigureAwait(false);

			throw new NotSupportedException(
				"A separated server gives a connection back for a socket only (ISshSocketCarrier). Use ISshCarrierRelay.");
		}

		(SshServerConnection? connection, SshDisconnectReason? refusal) = Admit(run, carrier, served: true);

		if (connection is null)
		{
			throw refusal is SshDisconnectReason reason
				? new SshDisconnectedException("The server refused the carrier.") { DisconnectReason = reason }
				: new InvalidOperationException("The server is not running.");
		}

		try
		{
			return await connection.Ready.WaitAsync(cancellationToken).ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			_ = connection.DisconnectAsync(SshDisconnectReason.ByApplication, description: null);

			// Nobody waits for the connection any more, so its failure is looked at here.
			_ = connection.Ready.ContinueWith(
				static ready => ready.Exception,
				CancellationToken.None,
				TaskContinuationOptions.OnlyOnFaulted,
				TaskScheduler.Default);

			throw;
		}
	}

	public async Task RelayAsync(ISshCarrier carrier, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(carrier);

		if (cancellationToken.IsCancellationRequested || _run is not { Stopping.IsCancellationRequested: false } run)
		{
			await carrier.DisposeAsync().ConfigureAwait(false);
			cancellationToken.ThrowIfCancellationRequested();

			throw new InvalidOperationException("The server is not running.");
		}

		if (RefusalOf(run.Current.Settings, carrier) is { } why)
		{
			await carrier.DisposeAsync().ConfigureAwait(false);

			throw new InvalidOperationException(why);
		}

		(SshServerConnection? connection, SshDisconnectReason? refusal) = Admit(run, carrier, served: false);

		if (connection is null)
		{
			throw refusal is SshDisconnectReason reason
				? new SshDisconnectedException("The server refused the carrier.") { DisconnectReason = reason }
				: new InvalidOperationException("The server is not running.");
		}

		try
		{
			await connection.Completed.WaitAsync(cancellationToken).ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			_ = connection.DisconnectAsync(SshDisconnectReason.ByApplication, description: null);

			throw;
		}
	}

	// What the listener handed out: admitted, or closed where the server may not read it.
	private void Take(Run run, ISshCarrier carrier)
	{
		if (RefusalOf(run.Current.Settings, carrier) is null)
		{
			_ = Admit(run, carrier, served: false);

			return;
		}

		SshServerLog.CarrierNotServed(run.Settings.Logger);
		Drop(run, carrier, carrier.RemoteEndPoint, SshDisconnectReason.ByApplication);
	}

	// A separated server takes what is a socket and nothing else, unless the application says that its own code may read
	// what clients send with the server's privilege.
	private static string? RefusalOf(SshServerSettings settings, ISshCarrier carrier) =>
		settings.Separation is null || settings.PumpsInProcessCarriers || carrier is SshFrontEndPipeCarrier or ISshSocketCarrier { Socket.SocketType: SocketType.Stream }
			? null
			: "A separated server serves only sockets and the streams of its front end feed: any other carrier would be read "
				+ "by code in the server's own process. SshServerOptions.PumpInProcessCarriers allows that.";

	// What outlives its connection is the server's, whatever configuration made it.
	private SshServerDetachedSessions Detached => LazyInitializer.EnsureInitialized(
		ref _detached,
		() => new SshServerDetachedSessions(() => _run is { Draining: false, Stopping.IsCancellationRequested: false }));

	public IReadOnlyList<SshServerConnectionInfo> List() =>
		[.. _connections.Values.Select(static connection => connection.Describe()), .. Detached.Held()];

	public async ValueTask<bool> DisconnectAsync(
		string connectionId,
		SshDisconnectReason reason = SshDisconnectReason.ByApplication,
		string? description = null,
		CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(connectionId);

		// Refuses a reserved reason before anything changes.
		_ = SshTransportMessages.Disconnect(reason, description ?? string.Empty);
		cancellationToken.ThrowIfCancellationRequested();

		bool open = _connections.TryGetValue(connectionId, out SshServerConnection? connection);

		if (open)
		{
			await connection!.DisconnectAsync(reason, description).WaitAsync(cancellationToken).ConfigureAwait(false);
			await connection.Completed.WaitAsync(cancellationToken).ConfigureAwait(false);
		}

		// After the connection, which holds nothing once it was asked to end.
		return await Detached.EndAsync(connectionId).WaitAsync(cancellationToken).ConfigureAwait(false) || open;
	}

	public IDisposable? Observe(string connectionId, ISshSessionOutputObserver observer, ReadOnlyMemory<byte> notice)
	{
		ArgumentNullException.ThrowIfNull(connectionId);
		ArgumentNullException.ThrowIfNull(observer);

		return _connections.TryGetValue(connectionId, out SshServerConnection? connection) ? connection.Output.Observe(observer, notice) : null;
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "One accept's failure never stops the listener.")]
	private async Task AcceptAsync(Run run)
	{
		CancellationToken stopping = run.Stopping.Token;
		TimeSpan delay = TimeSpan.Zero;

		while (!stopping.IsCancellationRequested)
		{
			try
			{
				ISshCarrier carrier = await run.Listener.AcceptAsync(stopping).ConfigureAwait(false);
				delay = TimeSpan.Zero;

				Take(run, carrier);
			}
			catch (OperationCanceledException) when (stopping.IsCancellationRequested)
			{
				return;
			}
			catch (ObjectDisposedException exception)
			{
				if (!stopping.IsCancellationRequested)
				{
					SshServerLog.ListenerLost(run.Settings.Logger, SshServerTelemetry.ErrorType(exception));
				}

				return;
			}
			catch (Exception exception)
			{
				SshServerLog.AcceptFailed(run.Settings.Logger, SshServerTelemetry.ErrorType(exception));
				delay = delay == TimeSpan.Zero ? FirstDelay : TimeSpan.FromTicks(Math.Min(delay.Ticks * 2, LongestDelay.Ticks));

				// A stop ends the wait; the loop then ends too.
				await Task.Delay(delay, run.Settings.TimeProvider, stopping)
					.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
			}
		}
	}

	// These keep what a client sends and what a login runs out of the server's process and identity. A configuration that
	// merely leaves one out would take that away from every later login, so only a start decides them.
	private static void RefuseModeChange(SshServerSettings current, SshServerSettings next)
	{
		if (next.RunsAsAccount != current.RunsAsAccount
			|| next.Separation is null != current.Separation is null
			|| next.Separation?.KeepsIdentity != current.Separation?.KeepsIdentity)
		{
			throw new InvalidOperationException(
				"A reload cannot change whether the server has operating system accounts or is separated. Start the server anew.");
		}
	}

	// The network process is started once, so that one that does not fit stops the start and not every connection.
	private async Task CheckNetworkProcessAsync(IServiceProvider provider, SshServerSettings settings, CancellationToken cancellationToken)
	{
		if (settings.RunsAsAccount)
		{
			// Separation is what gives a program the account's identity: whatever turned it off, nothing is served.
			if (settings.Separation is not { KeepsIdentity: false })
			{
				throw new InvalidOperationException(
					"A server with operating system accounts has to be separated, and its network processes give up its identity.");
			}

			SshAccountWork.Require(provider, settings.ServerName);
		}

		SshFrontEndFeedListenerFactory? feed = settings.Listener as SshFrontEndFeedListenerFactory;

		if (settings.Separation is not { } separation)
		{
			if (feed is not null)
			{
				throw new InvalidOperationException("The front end feed needs a separated server: its own process may not read the feed.");
			}

			return;
		}

		if (!OperatingSystem.IsLinux() && !OperatingSystem.IsWindows())
		{
			throw new PlatformNotSupportedException("A separated server runs on Linux and Windows.");
		}

		if (separation.MaximumProcesses < 1)
		{
			throw new InvalidOperationException("A separated server needs room for at least one network process.");
		}

		// The monitor signs the identification of the library; an extension that changes it cannot be served.
#pragma warning disable GBSSH010 // The draft hook is only looked for.
		if (settings.Extensions.OfType<ISshIdentificationExtension>().Any())
#pragma warning restore GBSSH010
		{
			throw new InvalidOperationException("A separated server takes no extension of the identification.");
		}

		// The layers of a carrier run in the server's process, so they too read what clients send with its privilege.
		if (settings.CarrierLayers.Count > 0 && !settings.PumpsInProcessCarriers)
		{
			throw new InvalidOperationException(
				"A separated server takes no carrier layer: it would run in the server's own process. "
				+ "SshServerOptions.PumpInProcessCarriers allows that.");
		}

		SshNetworkCommand command = separation.Command ?? SshNetworkCommand.Current();

		if (OperatingSystem.IsWindows())
		{
			// The listener checks the account of its front end on Windows.
			await SshNetworkCheck
				.RunWindowsAsync(command, provider, name, !separation.KeepsIdentity, separation.StartTimeout, settings.RunsAsAccount, cancellationToken)
				.ConfigureAwait(false);

			return;
		}

		if (!OperatingSystem.IsLinux())
		{
			return;
		}

		if (feed is not null && !separation.KeepsIdentity)
		{
			CheckFrontEndIdentity(feed, separation);
		}

		await SshNetworkCheck
			.RunAsync(command, provider, name, SshLinuxAccount.Of(separation), separation.StartTimeout, settings.RunsAsAccount, cancellationToken)
			.ConfigureAwait(false);
	}

	// The system tells accounts apart by their user ids, and two names may have one. The front end is to be neither the
	// server nor a network process, which can signal each other.
	[SupportedOSPlatform("linux")]
	private static void CheckFrontEndIdentity(SshFrontEndFeedListenerFactory feed, SshServerSeparationOptions separation)
	{
		// One that does not exist is refused by the listener.
		if (string.IsNullOrWhiteSpace(feed.FrontEndAccount) || SshLinuxAccount.Find(feed.FrontEndAccount) is not { } front)
		{
			return;
		}

		if (front.User == SshSeparationNative.EffectiveUser())
		{
			throw new InvalidOperationException("The front end needs a user id other than that of the server.");
		}

		if (front.User == SshLinuxAccount.Of(separation)?.User)
		{
			throw new InvalidOperationException("The front end needs a user id other than that of the network processes.");
		}
	}

	// Gives the connection, or why it was refused; neither when the server is stopping. Nothing here waits for the peer:
	// the connection runs on its own task. Where a layer names another client than the one that connected, the lists and
	// the share of the source are asked once that layer is up.
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The connection gives its place back.")]
	[SuppressMessage("Reliability", "CA2025:Ensure tasks using 'IDisposable' instances complete before the instances are disposed", Justification = "Only the connection's task disposes the place from here on.")]
	private (SshServerConnection? Connection, SshDisconnectReason? Refusal) Admit(Run run, ISshCarrier carrier, bool served)
	{
		// From a listener that handed it out too late: the stop may no longer see the connection.
		if (run.Stopping.IsCancellationRequested)
		{
			_ = DropAsync(run, carrier);

			return default;
		}

		// One configuration for all of this connection, counted as used from here so that no reload disposes it meanwhile.
		Configuration configuration = run.Use();
		SshServerSettings settings = configuration.Settings;
		EndPoint? remoteEndPoint = SshSourceAddress.Unmapped(carrier.RemoteEndPoint);

		bool layered = settings.CarrierLayers.Count > 0;

		// Before the counters, so that a source that is denied takes no room from others.
		if (!settings.LayersNameTheClient && !settings.Addresses.Admits(remoteEndPoint))
		{
			if (layered)
			{
				// Nothing of SSH can be sent before the layers are up.
				Drop(run, carrier, remoteEndPoint, SshDisconnectReason.HostNotAllowedToConnect);
			}
			else
			{
				Refuse(run, carrier, remoteEndPoint, SshDisconnectReason.HostNotAllowedToConnect);
			}

			_ = run.ReleaseAsync(configuration).AsTask();

			return (null, SshDisconnectReason.HostNotAllowedToConnect);
		}

		if (!run.Slots.TryTake(settings.LayersNameTheClient ? null : remoteEndPoint, out SshUnauthenticatedSlots.Slot? slot))
		{
			if (layered)
			{
				// Nothing of SSH can be sent before the layers are up.
				// Gaps EXP-G48, OPS-G14.
				Drop(run, carrier, remoteEndPoint, SshDisconnectReason.TooManyConnections);
			}
			else
			{
				Refuse(run, carrier, remoteEndPoint, SshDisconnectReason.TooManyConnections);
			}

			_ = run.ReleaseAsync(configuration).AsTask();

			return (null, SshDisconnectReason.TooManyConnections);
		}

		SshServerConnection connection = new(settings, remoteEndPoint, run.Refusals, served)
		{
			Detached = Detached,
			Retain = () => run.Retain(configuration),
			NetworkProcesses = run.NetworkProcesses,
		};

		// The stop may have taken the connections it waits for since it was checked for above.
		if (!run.TryAdd(_connections, connection))
		{
			_ = run.ReleaseAsync(configuration).AsTask();
			slot.Dispose();
			_ = DropAsync(run, carrier);

			return default;
		}

		_ = Task.Run(() => RunAsync(run, configuration, connection, carrier, slot));

		return (connection, null);
	}

	private async Task RunAsync(
		Run run,
		Configuration configuration,
		SshServerConnection connection,
		ISshCarrier carrier,
		SshUnauthenticatedSlots.Slot slot)
	{
		SshServerTelemetry.ConnectionOpened();
		await connection.RunAsync(carrier, slot).ConfigureAwait(false);
		SshServerTelemetry.ConnectionClosed();

		// Out of the list before anyone learns that it is gone.
		_ = _connections.TryRemove(connection.Id, out _);
		await run.ReleaseAsync(configuration).ConfigureAwait(false);
		connection.Complete();
	}

	// Closes a refused connection with nothing sent on it.
	private static void Drop(Run run, ISshCarrier carrier, EndPoint? remoteEndPoint, SshDisconnectReason reason)
	{
		SshServerLog.Refused(run.Settings.Logger, remoteEndPoint?.ToString(), reason);
		SshServerTelemetry.CountRefused(reason);
		run.Refusals.Record(remoteEndPoint, reason);
		_ = DropAsync(run, carrier);
	}

	// Telling a peer why lasts until it closes, so only so many are told at once and the rest are dropped.
	private static void Refuse(Run run, ISshCarrier carrier, EndPoint? remoteEndPoint, SshDisconnectReason reason)
	{
		SshServerLog.Refused(run.Settings.Logger, remoteEndPoint?.ToString(), reason);
		SshServerTelemetry.CountRefused(reason);
		run.Refusals.Record(remoteEndPoint, reason);
		_ = run.TryBeginRefusal() ? RefuseAsync(run, carrier, reason) : DropAsync(run, carrier);
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Nothing observes this task.")]
	private static async Task RefuseAsync(Run run, ISshCarrier carrier, SshDisconnectReason reason)
	{
		try
		{
			await SshTransport.RefuseAsync(carrier, run.Settings.TransportOptions([]), reason, cancellationToken: run.Stopping.Token)
				.ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (run.Stopping.IsCancellationRequested)
		{
			// The carrier is closed all the same.
		}
		catch (Exception exception)
		{
			SshServerLog.AcceptFailed(run.Settings.Logger, SshServerTelemetry.ErrorType(exception));
		}
		finally
		{
			run.EndRefusal();
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Nothing observes this task.")]
	private static async Task DropAsync(Run run, ISshCarrier carrier)
	{
		try
		{
			await carrier.DisposeAsync().ConfigureAwait(false);
		}
		catch (Exception exception)
		{
			SshServerLog.AcceptFailed(run.Settings.Logger, SshServerTelemetry.ErrorType(exception));
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The stop goes on whatever the listener does.")]
	private static async Task CloseListenerAsync(Run run)
	{
		try
		{
			await run.Listener.DisposeAsync().ConfigureAwait(false);
		}
		catch (Exception exception)
		{
			SshServerLog.CloseFailed(run.Settings.Logger, SshServerTelemetry.ErrorType(exception));
		}
	}

	private async Task StopAsync(Run run)
	{
		await run.Stopping.CancelAsync().ConfigureAwait(false);

		// A listener of a consumer may watch neither token, so it too has until the drain is over.
		Task listening = Task.WhenAll(CloseListenerAsync(run), run.Accepting);
		await listening.WaitAsync(run.Drain.Token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

		if (!listening.IsCompleted)
		{
			await listening.WaitAsync(ListenerGrace, run.Settings.TimeProvider).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
		}

		if (!listening.IsCompleted)
		{
			SshServerLog.ListenerLeftBehind(run.Settings.Logger);
		}

		SshServerConnection[] open = run.Close(_connections);

		// No held session outlives the drain or the stop; the connected ones end with their connections.
		await EndWithinGraceAsync(run, Detached.EndHeldAsync()).ConfigureAwait(false);

		if (run.Draining)
		{
			foreach (SshServerConnection connection in open)
			{
				connection.Drain();
			}
		}

		Task drained = Task.WhenAll(open.Select(static connection => connection.Completed));
		await drained.WaitAsync(run.Drain.Token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

		if (!drained.IsCompleted)
		{
			foreach (SshServerConnection connection in open.Where(static connection => !connection.Completed.IsCompleted))
			{
				_ = connection.DisconnectAsync(SshDisconnectReason.ByApplication, "The server is stopping.");
			}

			try
			{
				await drained.WaitAsync(Grace, run.Settings.TimeProvider).ConfigureAwait(false);
			}
			catch (TimeoutException)
			{
				foreach (SshServerConnection connection in open.Where(static connection => !connection.Completed.IsCompleted))
				{
					SshServerLog.LeftBehind(run.Settings.Logger, connection.Id);
				}
			}
		}

		// The sessions whose connections have ended with the stop, before what made them is disposed.
		await EndWithinGraceAsync(run, Detached.EndAsync(connectionId: null)).ConfigureAwait(false);
		await run.DisposeConfigurationsAsync().ConfigureAwait(false);
		_stopped = true;
		_run = null;
	}

	// A program that does not come back holds the stop only so long.
	private static async Task EndWithinGraceAsync(Run run, Task ending) =>
		await ending.WaitAsync(Grace, run.Settings.TimeProvider).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A service of a consumer that fails to close stops nothing.")]
	private static async ValueTask CloseConfigurationAsync(IServiceProvider configuration)
	{
		try
		{
			if (configuration is IAsyncDisposable asynchronous)
			{
				await asynchronous.DisposeAsync().ConfigureAwait(false);
			}
			else
			{
				(configuration as IDisposable)?.Dispose();
			}
		}
		catch (Exception exception)
		{
			ILogger? logger = null;
			SshServerLog.CloseFailed(logger, SshServerTelemetry.ErrorType(exception));
		}
	}

	/// <summary>One configuration and how many connections have it.</summary>
	private sealed class Configuration(SshServerSettings settings, IServiceProvider? owned)
	{
		public SshServerSettings Settings => settings;

		/// <summary>Gets the container to dispose with it, or <see langword="null"/> where it is the host's.</summary>
		public IServiceProvider? Owned { get; set; } = owned;

		public int Users { get; set; }

		public bool Replaced { get; set; }
	}

	private sealed class Prepared(Run run, Configuration configuration) : ISshPreparedConfiguration
	{
		private int _taken;

		public bool Apply()
		{
			ObjectDisposedException.ThrowIf(Interlocked.Exchange(ref _taken, 1) != 0, this);
			IReadOnlyList<string> before = run.Current.Settings.MiddlewareNames;
			bool used = run.TryReplace(configuration);

			if (!used)
			{
				_ = CloseConfigurationAsync(configuration.Owned!).AsTask();

				return false;
			}

			string[] dropped = [.. before.Except(configuration.Settings.MiddlewareNames, StringComparer.Ordinal)];

			if (dropped.Length > 0)
			{
				SshServerLog.MiddlewareDropped(configuration.Settings.Logger, string.Join(", ", dropped));
			}

			return used;
		}

		public ValueTask DisposeAsync() =>
			Interlocked.Exchange(ref _taken, 1) == 0 ? CloseConfigurationAsync(configuration.Owned!) : ValueTask.CompletedTask;
	}

	/// <summary>What one start of the server has made.</summary>
	[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "The token sources have no timer and no wait handle.")]
	private sealed class Run(SshServerSettings settings, ISshServerListener listener)
	{
		private readonly Lock _gate = new();

		// Its own, as the stop holds the other one while it begins.
		private readonly Lock _admission = new();
		private readonly List<Configuration> _replaced = [];
		private Configuration _current = new(settings, owned: null);
		private bool _closed;
		private Task? _stop;
		private int _refusing;

		/// <summary>Gets the settings the server started with, for what outlasts a reload.</summary>
		public SshServerSettings Settings => settings;

		public Configuration Current => Volatile.Read(ref _current);

		public volatile bool Draining;

		public ISshServerListener Listener => listener;

		public SshUnauthenticatedSlots Slots { get; } = new(settings.Defence, settings.TimeProvider);

		/// <summary>Gets the count of network processes, over every configuration of this start.</summary>
		public SshNetworkProcessLimit NetworkProcesses { get; } = new();

		public SshRefusalRecords Refusals { get; } = new(settings.Audit, settings.TimeProvider, settings.Logger);

		public CancellationTokenSource Stopping { get; } = new();

		/// <summary>Gets what is cancelled when the open connections have had their time.</summary>
		public CancellationTokenSource Drain { get; } = new();

		public Task Accepting { get; set; } = Task.CompletedTask;

		/// <summary>Gets the one stop, which the first call starts.</summary>
		public Task Stop(Func<Task> stop)
		{
			lock (_gate)
			{
				return _stop ??= stop();
			}
		}

		/// <summary>Adds a connection, unless the stop has taken the ones it waits for.</summary>
		public bool TryAdd(ConcurrentDictionary<string, SshServerConnection> connections, SshServerConnection connection)
		{
			lock (_admission)
			{
				if (_closed)
				{
					return false;
				}

				connections[connection.Id] = connection;

				return true;
			}
		}

		/// <summary>Takes the connections the stop waits for; none is added after that.</summary>
		public SshServerConnection[] Close(ConcurrentDictionary<string, SshServerConnection> connections)
		{
			lock (_admission)
			{
				_closed = true;

				return [.. connections.Values];
			}
		}

		/// <summary>Gets the current configuration and counts one more user of it.</summary>
		public Configuration Use()
		{
			lock (_admission)
			{
				_current.Users++;

				return _current;
			}
		}

		/// <summary>Counts one more user of a configuration, which keeps it until the returned value is disposed.</summary>
		public IAsyncDisposable Retain(Configuration configuration)
		{
			lock (_admission)
			{
				configuration.Users++;
			}

			return new Retained(this, configuration);
		}

		private sealed class Retained(Run run, Configuration configuration) : IAsyncDisposable
		{
			private int _released;

			public ValueTask DisposeAsync() =>
				Interlocked.Exchange(ref _released, 1) == 0 ? run.ReleaseAsync(configuration) : ValueTask.CompletedTask;
		}

		public ValueTask ReleaseAsync(Configuration configuration)
		{
			IServiceProvider? unused = null;

			lock (_admission)
			{
				if (--configuration.Users == 0 && configuration.Replaced)
				{
					unused = configuration.Owned;
					configuration.Owned = null;
					_ = _replaced.Remove(configuration);
				}
			}

			return unused is null ? ValueTask.CompletedTask : CloseConfigurationAsync(unused);
		}

		/// <summary>Uses another configuration from now on, unless a drain or stop has begun.</summary>
		public bool TryReplace(Configuration next)
		{
			IServiceProvider? unused = null;

			lock (_admission)
			{
				if (_closed || Draining || Stopping.IsCancellationRequested)
				{
					return false;
				}

				Configuration before = _current;
				before.Replaced = true;

				if (before.Users == 0)
				{
					unused = before.Owned;
					before.Owned = null;
				}
				else
				{
					_replaced.Add(before);
				}

				Slots.Update(next.Settings.Defence);
				next.Settings.BuiltInGuard?.Update(next.Settings.Defence);
				Volatile.Write(ref _current, next);
			}

			if (unused is not null)
			{
				_ = CloseConfigurationAsync(unused).AsTask();
			}

			return true;
		}

		/// <summary>Disposes what the reloads made, once no connection is left or those left are given up.</summary>
		public async ValueTask DisposeConfigurationsAsync()
		{
			List<IServiceProvider> owned = [];

			lock (_admission)
			{
				foreach (Configuration configuration in _replaced.Append(_current))
				{
					if (configuration.Owned is { } made)
					{
						owned.Add(made);
						configuration.Owned = null;
					}
				}

				_replaced.Clear();
			}

			foreach (IServiceProvider made in owned)
			{
				await CloseConfigurationAsync(made).ConfigureAwait(false);
			}
		}

		// As many at once as may be waiting to authenticate.
		public bool TryBeginRefusal()
		{
			if (Interlocked.Increment(ref _refusing) <= Current.Settings.Defence.MaximumUnauthenticatedConnections)
			{
				return true;
			}

			EndRefusal();

			return false;
		}

		public void EndRefusal() => Interlocked.Decrement(ref _refusing);
	}
}
