// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.TestDoubles;

/// <summary>
/// One platform family with a scripted device: the device type to open, the device that plays the platform, and a command that platform answers.
/// </summary>
/// <param name="DeviceType">The device type the session is opened with, which names the platform.</param>
/// <param name="Attach">Creates the scripted device on a fake clock.</param>
/// <param name="Command">A command the device answers.</param>
/// <param name="HasConfigMode">Whether the session can enter the configuration mode of the device without a secret or a privilege the script does not give it.</param>
/// <param name="Telnet">Whether the device is reached over Telnet, so that the session logs in with a dialog; otherwise it is reached over SSH.</param>
public sealed record LatencyDevice(string DeviceType, Func<ManualTimeProvider, ScriptedDeviceTransport> Attach, string Command, bool HasConfigMode = false, bool Telnet = false)
{
	/// <summary>Gets the name of the device in the catalogue: the device type, and the protocol after it when the device is reached over Telnet.</summary>
	/// <value>For example <c>cisco_ios</c> and <c>cisco_ios over telnet</c>, which tell the two scripted devices of one platform apart.</value>
	public string Id => Telnet ? DeviceType + " over telnet" : DeviceType;

	/// <summary>Gets the descriptor of the session protocol that the scripted device stands in for.</summary>
	/// <value>The Telnet-like descriptor for a device reached over Telnet, the SSH-like one otherwise.</value>
	public TransportDescriptor Protocol => Telnet ? TransportDescriptor.ForTelnetLike() : TransportDescriptor.ForSshLike();

	/// <summary>Creates the device wrapped in a transport that records every wait.</summary>
	/// <param name="script">The fake clock of the script.</param>
	/// <param name="sleep">Whether a wait also sleeps on the real clock.</param>
	/// <returns>The transport; the session that is opened over it owns it. A factory method keeps the disposal analysis quiet.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="script"/> is <see langword="null"/>.</exception>
	public WallClockTransport Play(ManualTimeProvider script, bool sleep)
	{
		ArgumentNullException.ThrowIfNull(script);

		return new(Attach(script), script, sleep);
	}
}

/// <summary>
/// The scripted devices of the platform families, one per descriptor family and transport shape: the catalogue the latency measurements and the checks of the quiet windows share.
/// </summary>
public static class SetupLatencyDevices
{
	private const string DEFAULT_COMMAND = "show version";

	/// <summary>Gets the devices.</summary>
	public static IReadOnlyList<LatencyDevice> All { get; } =
	[
		new("generic", static time => TestSessions.NewTransport(time, "router#"), DEFAULT_COMMAND),
		new("linux", static time => new LinuxShellScript().Attach(time), "uname -a", HasConfigMode: true),
		new("vyos", static time => new VyosScript().Attach(time), DEFAULT_COMMAND, HasConfigMode: true),
		new("nokia_srl", static time => new NokiaSrlScript().Attach(time), DEFAULT_COMMAND),
		new("mikrotik_routeros", static time => new MikroTikScript().Attach(time), "/system identity print"),
		new("frr", static time => new FrrScript().Attach(time), DEFAULT_COMMAND, HasConfigMode: true),
		new("juniper_junos", static time => new JunosScript().Attach(time), DEFAULT_COMMAND, HasConfigMode: true),
		new("paloalto_panos", static time => new PanosScript().Attach(time), "show system info", HasConfigMode: true),
		new("cisco_ios", static time => new CiscoIosScript("router", startPrivileged: true).Attach(time), DEFAULT_COMMAND, HasConfigMode: true),
		new("huawei", static time => new HuaweiScript().Attach(time), "display version", HasConfigMode: true),
		new("huawei_vrpv8", static time => new HuaweiScript(vrpv8: true).Attach(time), "display version", HasConfigMode: true),
		new("cisco_nxos", static time => new NxosScript().Attach(time), DEFAULT_COMMAND),
		new("arista_eos", static time => new EosScript().Attach(time), DEFAULT_COMMAND),
		new("fortinet", static time => new FortinetScript().Attach(time), "get system status"),
		new("cisco_xr", static time => new XrScript().Attach(time), DEFAULT_COMMAND, HasConfigMode: true),
		new("cisco_asa", static time => new AsaScript().Attach(time), DEFAULT_COMMAND, HasConfigMode: true),
		new("cisco_ios", static time => LoginRouter(time, login: true), DEFAULT_COMMAND, Telnet: true),
		new("generic", static time => LoginRouter(time, login: false), DEFAULT_COMMAND, Telnet: true),
	];

	// A router that is reached over Telnet: it asks for the user name and the password (or shows its prompt at once), then answers the setup commands and everything else the way a router does.
	private static ScriptedDeviceTransport LoginRouter(ManualTimeProvider time, bool login)
	{
		const string PROMPT = "lab-r1#";
		ScriptedDeviceTransport transport = TestSessions.NewTransport(time, PROMPT);
		int stage = login ? 0 : 2;
		_ = transport.Emit(login ? "\r\nUser Access Verification\r\n\r\nUsername: " : "\r\n" + PROMPT);
		transport.Responder = write =>
		{
			string line = write.TrimEnd('\r', '\n');
			switch (stage)
			{
				case 0 when line.Length > 0:
					stage = 1;
					return [new ScriptChunk("Password: ")];
				case 1 when line.Length > 0:
					stage = 2;
					return [new ScriptChunk(line + "\r\n\r\n" + PROMPT)];
				case < 2:
					return [];
				default:
					return line switch
					{
						"" => [new ScriptChunk("\r\n" + PROMPT)],
						"terminal width 511" or "terminal length 0" => [new ScriptChunk(line + "\r\n" + PROMPT)],
						_ => [new ScriptChunk(line + "\r\n% Invalid input detected at '^' marker.\r\n" + PROMPT)],
					};
			}
		};
		return transport;
	}

	/// <summary>Creates the connection options of a scripted device.</summary>
	/// <param name="id">The name of the device in the catalogue (<see cref="LatencyDevice.Id"/>).</param>
	/// <param name="clock">The clock the session measures with.</param>
	/// <returns>Options with fixed credentials, the device type of the device and the descriptor of its session protocol.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="id"/> or <paramref name="clock"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="id"/> is blank.</exception>
	public static DeviceConnectionOptions Options(string id, TimeProvider clock)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(id);
		ArgumentNullException.ThrowIfNull(clock);

		LatencyDevice device = All.Single(candidate => candidate.Id == id);
		return new()
		{
			Host = "device.example.com",
			Port = 22,
			DeviceType = device.DeviceType,
			Username = "netops",
			Password = TestSessions.PASSWORD,
			PrivilegedModeSecret = TestSessions.SECRET,
			TimeProvider = clock,
			ReadTimeout = TimeSpan.FromSeconds(10),
			ConfigReadTimeout = TimeSpan.FromSeconds(15),
			SessionCloseTimeout = new NetTillerOptions().SessionCloseTimeout,
			DriverRegistry = AllDrivers.Registry,
			Transport = device.Protocol,
		};
	}
}
