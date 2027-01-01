// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// One scripted device, its SSH server and a client pointed at it: the arrangement of nearly every real-SSH test.
/// </summary>
internal sealed class ScriptedRig : IAsyncDisposable
{
	private ScriptedRig(DeviceScenario scenario, ScriptedSshServer server, ScriptedClient host)
	{
		Scenario = scenario;
		Server = server;
		Host = host;
	}

	/// <summary>Gets the scenario the server plays.</summary>
	public DeviceScenario Scenario { get; }

	/// <summary>Gets the SSH server.</summary>
	public ScriptedSshServer Server { get; }

	/// <summary>Gets the client host (provider, metrics).</summary>
	public ScriptedClient Host { get; }

	/// <summary>Gets the client under test.</summary>
	public INetTillerClient Client => Host.Client;

	/// <summary>Gets the target that addresses the server.</summary>
	public DeviceTarget Target => Host.Target;

	/// <summary>Starts a server for a device type and a client for it.</summary>
	/// <param name="deviceType">The registered device type; its scenario decides which simulator plays.</param>
	/// <param name="serverOptions">The server options; <see langword="null"/> for the defaults.</param>
	/// <param name="customizeDevice">A hook that changes each simulated device; <see langword="null"/> for none.</param>
	/// <param name="configure">Further client option changes.</param>
	/// <param name="withSecret">Whether the client carries the scenario's enable secret.</param>
	/// <param name="scenarioDeviceType">The device type whose scenario plays the server, when it is not <paramref name="deviceType"/> (a device type the catalogue has no scenario for, such as a Telnet one).</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the rig; dispose it when the test ends.</returns>
	public static async Task<ScriptedRig> StartAsync(
		string deviceType,
		ScriptedServerOptions? serverOptions = null,
		Action<ScriptedDevice>? customizeDevice = null,
		Action<NetTillerOptions>? configure = null,
		bool withSecret = true,
		string? scenarioDeviceType = null,
		CancellationToken cancellationToken = default)
	{
		DeviceScenario scenario = DeviceScenarios.For(scenarioDeviceType ?? deviceType);
		ScriptedSshServer server = await scenario.StartServerAsync(serverOptions, customizeDevice, cancellationToken: cancellationToken);
		try
		{
			ScriptedClient host = ScriptedClient.Create(
				server,
				deviceType,
				options =>
				{
					options.PrivilegedModeSecret = withSecret ? scenario.PrivilegedModeSecret : null;
					configure?.Invoke(options);
				});
			return new ScriptedRig(scenario, server, host);
		}
		catch
		{
			await server.DisposeAsync();
			throw;
		}
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		Host.Dispose();
		await Server.DisposeAsync();
	}
}
