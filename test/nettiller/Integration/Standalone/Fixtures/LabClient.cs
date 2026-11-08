// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;

using Microsoft.Extensions.Logging;

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// A NetTiller client built the way a consumer builds it, for the lab rows: its own meter factory (so the abandoned closes counted are this client's, not those of every client in the process), its own log
/// capture (everything the client logged, to assert what must never be in it) and no defaults beyond what the caller sets.
/// </summary>
internal sealed class LabClient : IDisposable
{
	private readonly ServiceProvider _provider;

	private readonly MeterListener _meters = new();

	private long _abandonedCloses;

	private LabClient(ServiceProvider provider, DeviceTarget target, CapturingLoggerProvider logs)
	{
		_provider = provider;
		Target = target;
		Logs = logs;
		Client = provider.GetRequiredService<INetTillerClient>();

		IMeterFactory factory = provider.GetRequiredService<IMeterFactory>();
		_meters.InstrumentPublished = (instrument, listener) =>
		{
			if (ReferenceEquals(instrument.Meter.Scope, factory) && string.Equals(instrument.Name, "nettiller.session.dispose.abandoned", StringComparison.Ordinal))
			{
				listener.EnableMeasurementEvents(instrument);
			}
		};
		_meters.SetMeasurementEventCallback<long>((_, measurement, _, _) => _ = Interlocked.Add(ref _abandonedCloses, measurement));
		_meters.Start();
	}

	/// <summary>Gets the client under test.</summary>
	public INetTillerClient Client { get; }

	/// <summary>Gets the target the client was built for.</summary>
	public DeviceTarget Target { get; }

	/// <summary>Gets everything the client logged.</summary>
	public CapturingLoggerProvider Logs { get; }

	/// <summary>Gets how many session closes the client abandoned after <c>SessionCloseTimeout</c> (the <c>nettiller.session.dispose.abandoned</c> metric).</summary>
	public long AbandonedCloses => Interlocked.Read(ref _abandonedCloses);

	/// <summary>Creates a client for an SSH server: the login and the device type (<see cref="SshTarget.Apply"/>) and the Strict pin of the server (<see cref="SshTarget.ApplySsh"/>), then the caller's changes.</summary>
	/// <param name="target">The server.</param>
	/// <param name="configure">Further option changes, applied last.</param>
	/// <param name="configureSsh">Further changes to the options of the SSH transport, applied last.</param>
	/// <returns>The client; dispose it when the test ends.</returns>
	public static LabClient Create(SshTarget target, Action<NetTillerOptions>? configure = null, Action<SshOptions>? configureSsh = null)
	{
		ArgumentNullException.ThrowIfNull(target);

		return Create(
			target.ToDeviceTarget(),
			options =>
			{
				target.Apply(options);
				configure?.Invoke(options);
			},
			ssh =>
			{
				target.ApplySsh(ssh);
				configureSsh?.Invoke(ssh);
			});
	}

	/// <summary>Creates a client for any target with exactly the options the caller sets; the SSH transport package is added.</summary>
	/// <param name="target">The device.</param>
	/// <param name="configure">The option changes.</param>
	/// <param name="configureSsh">The changes to the options of the SSH transport, or <see langword="null"/> for its defaults.</param>
	/// <returns>The client; dispose it when the test ends.</returns>
	public static LabClient Create(DeviceTarget target, Action<NetTillerOptions> configure, Action<SshOptions>? configureSsh = null)
	{
		ArgumentNullException.ThrowIfNull(target);
		ArgumentNullException.ThrowIfNull(configure);

		CapturingLoggerProvider logs = new();
		ServiceCollection services = new();
		_ = services.AddMetrics();
		_ = services.AddLogging(logging => logging.ClearProviders().AddProvider(logs).SetMinimumLevel(LogLevel.Debug));
		_ = services.AddNetTillerWithDefaultDrivers(configure).UseSshProtocol(configureSsh);
		return new LabClient(services.BuildServiceProvider(), target, logs);
	}

	/// <summary>Creates a client for any target with exactly the options the caller sets; the Telnet transport package is added instead of the SSH one.</summary>
	/// <param name="target">The device.</param>
	/// <param name="configure">The option changes.</param>
	/// <param name="configureTelnet">The changes to the options of the Telnet transport (Telnet is off until <see cref="TelnetOptions.Allow"/> is set), or <see langword="null"/> for its defaults.</param>
	/// <returns>The client; dispose it when the test ends.</returns>
	public static LabClient CreateTelnet(DeviceTarget target, Action<NetTillerOptions> configure, Action<TelnetOptions>? configureTelnet = null)
	{
		ArgumentNullException.ThrowIfNull(target);
		ArgumentNullException.ThrowIfNull(configure);

		CapturingLoggerProvider logs = new();
		ServiceCollection services = new();
		_ = services.AddMetrics();
		_ = services.AddLogging(logging => logging.ClearProviders().AddProvider(logs).SetMinimumLevel(LogLevel.Debug));
		_ = services.AddNetTillerWithDefaultDrivers(configure).UseTelnetProtocol(configureTelnet);
		return new LabClient(services.BuildServiceProvider(), target, logs);
	}

	/// <inheritdoc/>
	public void Dispose()
	{
		_meters.Dispose();
		_provider.Dispose();
	}
}
