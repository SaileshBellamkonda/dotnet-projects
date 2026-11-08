// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// A NetTiller client built the way a consumer builds it (<c>AddNetTiller</c> on a service collection, <c>INetTillerClient</c> from the provider),
/// with the SSH transport package added, pointed at a <see cref="ScriptedSshServer"/> with the host key pinned to the server's key.
/// </summary>
internal sealed class ScriptedClient : IDisposable
{
	private readonly ServiceProvider _provider;

	private readonly MeterListener _meters = new();

	private long _abandonedCloses;

	private ScriptedClient(ServiceProvider provider, DeviceTarget target)
	{
		_provider = provider;
		Target = target;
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

	/// <summary>Gets the target that addresses the server.</summary>
	public DeviceTarget Target { get; }

	/// <summary>Gets the service provider, for tests that resolve more than the client.</summary>
	public IServiceProvider Services => _provider;

	/// <summary>Gets how many session closes the client abandoned after <c>SessionCloseTimeout</c> (the <c>nettiller.session.dispose.abandoned</c> metric).</summary>
	public long AbandonedCloses => Interlocked.Read(ref _abandonedCloses);

	/// <summary>
	/// Creates a client for a server: password login with the default account, Strict host-key verification pinned to the server key.
	/// </summary>
	/// <param name="server">The server to connect to.</param>
	/// <param name="deviceType">The device type of the target.</param>
	/// <param name="configure">Further option changes.</param>
	/// <param name="configureServices">Further service registrations, applied after <c>AddNetTiller</c>.</param>
	/// <param name="configureSsh">Further changes to the options of the SSH transport, applied after the pin of the server.</param>
	/// <returns>The client; dispose it when the test ends.</returns>
	public static ScriptedClient Create(ScriptedSshServer server, string deviceType, Action<NetTillerOptions>? configure = null, Action<IServiceCollection>? configureServices = null, Action<SshOptions>? configureSsh = null)
	{
		ArgumentNullException.ThrowIfNull(server);
		ArgumentException.ThrowIfNullOrWhiteSpace(deviceType);

		ServiceCollection services = new();
		services.AddMetrics();
		services
			.AddNetTillerWithDefaultDrivers(options =>
			{
				ApplyDefaults(options, server, deviceType);
				configure?.Invoke(options);
			})
			.UseSshProtocol(ssh =>
			{
				ApplySshDefaults(ssh, server);
				configureSsh?.Invoke(ssh);
			});
		configureServices?.Invoke(services);
		return new ScriptedClient(services.BuildServiceProvider(), new DeviceTarget(ScriptedSshServer.Host, server.Port, deviceType));
	}

	/// <summary>
	/// Creates a client for a scenario: like <see cref="Create(ScriptedSshServer, string, Action{NetTillerOptions}?, Action{IServiceCollection}?, Action{SshOptions}?)"/>, plus the enable secret when
	/// the scenario has an enable mode (the client then elevates on connect: <c>enable</c>, or <c>sudo -s</c> on <c>linux</c>).
	/// </summary>
	/// <param name="server">The server to connect to.</param>
	/// <param name="scenario">The scenario the server plays.</param>
	/// <param name="configure">Further option changes.</param>
	/// <returns>The client; dispose it when the test ends.</returns>
	public static ScriptedClient Create(ScriptedSshServer server, DeviceScenario scenario, Action<NetTillerOptions>? configure = null)
	{
		ArgumentNullException.ThrowIfNull(scenario);

		return Create(
			server,
			scenario.DeviceType,
			options =>
			{
				options.PrivilegedModeSecret = scenario.PrivilegedModeSecret;
				configure?.Invoke(options);
			});
	}

	/// <summary>Applies the defaults every scripted client shares.</summary>
	/// <param name="options">The options to fill.</param>
	/// <param name="server">The server the options point at.</param>
	/// <param name="deviceType">The device type.</param>
	public static void ApplyDefaults(NetTillerOptions options, ScriptedSshServer server, string deviceType)
	{
		ArgumentNullException.ThrowIfNull(options);
		ArgumentNullException.ThrowIfNull(server);

		options.Username = ScriptedCredentials.USER;
		options.Password = ScriptedCredentials.PASSWORD;
		options.DeviceType = deviceType;
		options.ConnectionTimeout = TimeSpan.FromSeconds(15);
		options.ReadTimeout = TimeSpan.FromSeconds(15);
		options.SessionAcquireTimeout = TimeSpan.FromSeconds(10);
		options.SessionCloseTimeout = TimeSpan.FromSeconds(2);
	}

	/// <summary>Applies the SSH defaults every scripted client shares: Strict host-key verification pinned to the key of the server.</summary>
	/// <param name="options">The SSH options to fill.</param>
	/// <param name="server">The server the options point at.</param>
	public static void ApplySshDefaults(SshOptions options, ScriptedSshServer server)
	{
		ArgumentNullException.ThrowIfNull(options);
		ArgumentNullException.ThrowIfNull(server);

		options.HostKeyVerification = SshHostKeyVerificationMode.Strict;
		options.HostKeyFingerprints[server.Endpoint] = ScriptedSshServer.HostKeyFingerprintSha256;
	}

	/// <inheritdoc/>
	public void Dispose()
	{
		_meters.Dispose();
		_provider.Dispose();
	}
}
