// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// One scripted device, its Telnet server and a client pointed at it: the Telnet-flavoured analog of <see cref="ScriptedRig"/>.
/// </summary>
/// <remarks>
/// The device catalogue (<see cref="DeviceScenarios"/>) names a scenario by a device type, which names a platform only: the same scenario plays the server whatever session protocol the client selects, so the
/// client of this rig selects Telnet and connects with the device type of the scenario.
/// </remarks>
internal sealed class ScriptedTelnetRig : IDisposable
{
	private ScriptedTelnetRig(DeviceScenario scenario, ScriptedTelnetServer server, ScriptedTelnetClient host)
	{
		Scenario = scenario;
		Server = server;
		Host = host;
	}

	/// <summary>Gets the scenario the server plays.</summary>
	public DeviceScenario Scenario { get; }

	/// <summary>Gets the Telnet server.</summary>
	public ScriptedTelnetServer Server { get; }

	/// <summary>Gets the client host (provider, metrics).</summary>
	public ScriptedTelnetClient Host { get; }

	/// <summary>Gets the client under test.</summary>
	public INetTillerClient Client => Host.Client;

	/// <summary>Gets the target that addresses the server.</summary>
	public DeviceTarget Target => Host.Target;

	/// <summary>Starts a Telnet server for a scenario and a client for it.</summary>
	/// <param name="deviceType">The device type the client connects with; its platform accepts a login dialog.</param>
	/// <param name="scenarioDeviceType">The device type whose scenario plays the server (its simulator and expectations); defaults to <paramref name="deviceType"/> when omitted.</param>
	/// <param name="serverOptions">The server options; <see langword="null"/> for the defaults (a Username/Password login exchange).</param>
	/// <param name="customizeDevice">A hook that changes each simulated device; <see langword="null"/> for none.</param>
	/// <param name="configure">Further client option changes.</param>
	/// <param name="withSecret">Whether the client carries the scenario's enable secret.</param>
	/// <param name="allowTelnet">The value of <see cref="TelnetOptions.Allow"/> of the client: <see langword="true"/> unless a test proves the refusal.</param>
	/// <returns>The rig; dispose it when the test ends.</returns>
	public static ScriptedTelnetRig Start(
		string deviceType,
		string? scenarioDeviceType = null,
		ScriptedTelnetServerOptions? serverOptions = null,
		Action<ScriptedDevice>? customizeDevice = null,
		Action<NetTillerOptions>? configure = null,
		bool withSecret = true,
		bool allowTelnet = true)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(deviceType);

		DeviceScenario scenario = DeviceScenarios.For(scenarioDeviceType ?? deviceType);
		Func<ScriptedDevice> create = scenario.Create;
		Func<ScriptedDevice> factory = customizeDevice is null
			? create
			: () =>
			{
				ScriptedDevice device = create();
				customizeDevice(device);
				return device;
			};

		ScriptedTelnetServer server = new(factory, (serverOptions ?? new ScriptedTelnetServerOptions()) with { DelayedOutputWindow = scenario.DelayedOutputWindow });
		try
		{
			ScriptedTelnetClient host = ScriptedTelnetClient.Create(
				server,
				deviceType,
				options =>
				{
					options.PrivilegedModeSecret = withSecret ? scenario.PrivilegedModeSecret : null;
					configure?.Invoke(options);
				},
				allowTelnet: allowTelnet);
			return new ScriptedTelnetRig(scenario, server, host);
		}
		catch
		{
			server.Dispose();
			throw;
		}
	}

	/// <inheritdoc/>
	public void Dispose()
	{
		Host.Dispose();
		Server.Dispose();
	}
}
