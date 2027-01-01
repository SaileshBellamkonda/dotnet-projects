// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;

using GoldBull.NetTiller.TestKit.Fixtures;

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// A NetTiller client built the way a consumer builds it (<c>AddNetTillerWithDefaultDrivers</c> and <c>UseSshProtocol</c> on a service collection), pointed at a <see cref="ScriptedSshServer"/> that plays one of the scripted devices, with the
/// host key pinned to the key of the server and a logger that keeps every message. The fault and chaos tests of the SSH transport drive a device through it, so the failure they read is the one a caller of the client gets.
/// </summary>
internal sealed class ScriptedDeviceHost : IAsyncDisposable
{
	private const string ABANDONED_CLOSE_COUNTER = "nettiller.session.dispose.abandoned";

	private readonly ServiceProvider _provider;

	private readonly MeterListener _meters = new();

	private long _abandonedCloses;

	private ScriptedDeviceHost(ScriptedSshServer server, ServiceProvider provider, DeviceTarget target, CapturedLogs logs)
	{
		Server = server;
		_provider = provider;
		Target = target;
		Logs = logs;
		Client = provider.GetRequiredService<INetTillerClient>();

		IMeterFactory factory = provider.GetRequiredService<IMeterFactory>();
		_meters.InstrumentPublished = (instrument, listener) =>
		{
			if (ReferenceEquals(instrument.Meter.Scope, factory) && string.Equals(instrument.Name, ABANDONED_CLOSE_COUNTER, StringComparison.Ordinal))
			{
				listener.EnableMeasurementEvents(instrument);
			}
		};
		_meters.SetMeasurementEventCallback<long>((_, measurement, _, _) => _ = Interlocked.Add(ref _abandonedCloses, measurement));
		_meters.Start();
	}

	/// <summary>Gets the server that plays the device.</summary>
	internal ScriptedSshServer Server { get; }

	/// <summary>Gets the client under test.</summary>
	internal INetTillerClient Client { get; }

	/// <summary>Gets the client that opens leases.</summary>
	internal INetTillerDeviceClient Devices => _provider.GetRequiredService<INetTillerDeviceClient>();

	/// <summary>Gets the target that addresses the server.</summary>
	internal DeviceTarget Target { get; }

	/// <summary>Gets everything the client logged.</summary>
	internal CapturedLogs Logs { get; }

	/// <summary>Gets how many session closes the client abandoned after <c>SessionCloseTimeout</c>.</summary>
	internal long AbandonedCloses => Interlocked.Read(ref _abandonedCloses);

	/// <summary>Starts a server that plays a scripted device and a client for it: password login with the account of the server, strict host-key verification pinned to the key of the server.</summary>
	/// <param name="deviceType">The device type of the scripted device.</param>
	/// <param name="serverOptions">The behaviour switches of the server; <see langword="null"/> for the defaults.</param>
	/// <param name="configure">Further changes to the options of the client.</param>
	/// <param name="configureSsh">Further changes to the options of the SSH transport, applied after the pin of the server.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the host; dispose it when the test ends.</returns>
	internal static async Task<ScriptedDeviceHost> StartAsync(string deviceType, ScriptedServerOptions? serverOptions = null, Action<NetTillerOptions>? configure = null, Action<SshOptions>? configureSsh = null, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(deviceType);

		ScriptedSshServer server = await DeviceScenarios.For(deviceType).StartServerAsync(serverOptions, cancellationToken: cancellationToken);
		try
		{
			CapturedLogs logs = new();
			ServiceCollection services = new();
			_ = services.AddMetrics();
			_ = services.AddLogging(builder => builder.SetMinimumLevel(LogLevel.Trace).AddProvider(logs));
			_ = services
				.AddNetTillerWithDefaultDrivers(options =>
				{
					options.Username = ScriptedCredentials.USER;
					options.Password = ScriptedCredentials.PASSWORD;
					options.DeviceType = deviceType;
					options.ConnectionTimeout = TimeSpan.FromSeconds(15);
					options.ReadTimeout = TimeSpan.FromSeconds(15);
					options.SessionAcquireTimeout = TimeSpan.FromSeconds(10);
					options.SessionCloseTimeout = TimeSpan.FromSeconds(10);
					configure?.Invoke(options);
				})
				.UseSshProtocol(ssh =>
				{
					ssh.HostKeyVerification = SshHostKeyVerificationMode.Strict;
					ssh.HostKeyFingerprints[server.Endpoint] = ScriptedSshServer.HostKeyFingerprintSha256;
					configureSsh?.Invoke(ssh);
				});
			return new ScriptedDeviceHost(server, services.BuildServiceProvider(), new DeviceTarget(ScriptedSshServer.Host, server.Port, deviceType), logs);
		}
		catch
		{
			await server.DisposeAsync();
			throw;
		}
	}

	/// <summary>Runs an operation on one session and reports how it failed and whether the session still vouched for its shell when it did.</summary>
	/// <param name="operation">The operation: what it does on the session.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the operation to complete.</param>
	/// <returns>The failure the operation ended in, or <see langword="null"/> when it succeeded, and whether the engine could vouch for the shell of the session at that moment.</returns>
	internal async Task<(NetTillerException? Failure, bool ShellStateKnown)> FailureOfAsync(Func<DeviceSession, CancellationToken, Task> operation, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(operation);

		NetTillerException? failure = null;
		bool known = true;
		_ = await Client.ExecuteAsync(Target, async (session, token) =>
		{
			try
			{
				await operation(session, token);
			}
			catch (NetTillerException ex)
			{
				failure = ex;
				known = session.IsShellStateKnown;
			}

			return true;
		}, cancellationToken);
		return (failure, known);
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		_meters.Dispose();
		try
		{
			await _provider.DisposeAsync();
		}
		finally
		{
			await Server.DisposeAsync();
		}
	}

	/// <summary>A logger provider whose loggers keep the text of every message and of its exception.</summary>
	internal sealed class CapturedLogs : ILoggerProvider
	{
		private readonly ConcurrentQueue<string> _entries = new();

		/// <summary>Gets what was logged, in order: the message, and the whole exception after a bar when there was one.</summary>
		internal IReadOnlyList<string> Entries => [.. _entries];

		/// <inheritdoc/>
		public ILogger CreateLogger(string categoryName) => new Capture(_entries);

		/// <inheritdoc/>
		public void Dispose()
		{
		}

		private sealed class Capture(ConcurrentQueue<string> entries) : ILogger
		{
			/// <inheritdoc/>
			public IDisposable? BeginScope<TState>(TState state)
				where TState : notnull => null;

			/// <inheritdoc/>
			public bool IsEnabled(LogLevel logLevel) => true;

			/// <inheritdoc/>
			public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
			{
				ArgumentNullException.ThrowIfNull(formatter);

				entries.Enqueue(exception is null ? formatter(state, exception) : formatter(state, exception) + " | " + exception);
			}
		}
	}
}
