// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Arista;

/// <summary>
/// Tests of the data that travels with the Arista driver: the detection fingerprint, the description of the platform (name, logins, dialog login, prompt, terminal, setup, enable, configuration mode, retrieval, save, rejections and commit model), the port-state profile,
/// the config family <c>eos</c> with the three rules that drop the header comments of an EOS configuration, and the fact that each of them is in force exactly when the verb that adds the driver was called and is gone, or never was there, when it was not.
/// </summary>
/// <remarks>
/// <para>
/// Every expectation is a fixed literal. The fingerprint, the description and the three rules are what the platform was written from, so a change to one of them is a change to what the platform recognizes, sends and hashes, and must be made on purpose. Every row of the
/// shape table is a device type, a line and whether the normalizer of a host that added the driver drops the line; all matching is case-insensitive over one whole line, and a line that is kept loses its trailing white space. The same table is run against a host that did
/// not add the driver and against the normalizer that is made with its public constructor, which knows no vendor data. The device that the detection tests play is scripted in the test: it prints the reply of <c>show version</c> that the row of the theory asks for.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class AristaDataTests
{
	private const string DEVICE_TYPE = "arista_eos";

	private const string HOST_OWNER = "Acme.Host";

	private const string TIME_HEADER = "! Time: Tue Jan  1 00:00:00 2030";

	private const string COMMAND_HEADER = "! Command: show running-config";

	private const string MODIFIED_HEADER = "! Startup-config last modified at  Tue Jan  1 00:00:00 2030 by backupsvc";

	private const string WITH_HEADERS = TIME_HEADER + "\n" + COMMAND_HEADER + "\n" + MODIFIED_HEADER + "\nhostname r1";

	private const string STABLE_LINES = "hostname r1";

	// The prompt of a device as a generic session sees it, with the line end before it.
	private const string HOST_PROMPT = "\r\nhost# ";

	// The fixed text of the problem that a profile added for a platform whose description holds one gets.
	private const string HELD_TEXT = "The description of the platform holds an entry under this key, so this call changed nothing. Update the extension to replace the entry.";

	private static readonly (string DeviceType, string Line, bool Dropped)[] _rows =
	[
		// eos.time-header: one exclamation mark, optional white space, the word and a colon, then anything (also nothing).
		("arista_eos", "! Time: Tue Jan  1 00:00:00 2030", true),
		("arista_eos", "!Time: Tue Jan  1 00:00:00 2030", true),
		("arista_eos", "!   Time: Tue Jan  1 00:00:00 2030", true),
		("arista_eos", "!\tTime: Tue Jan  1 00:00:00 2030", true),
		("ARISTA_EOS", "! Time: Tue Jan  1 00:00:00 2030", true),
		("arista_eos", "! TIME: Tue Jan  1 00:00:00 2030", true),
		("arista_eos", "! time: Tue Jan  1 00:00:00 2030", true),
		("arista_eos", "  ! Time: Tue Jan  1 00:00:00 2030", true),
		("arista_eos", "\t! Time: Tue Jan  1 00:00:00 2030", true),
		("arista_eos", "! Time:", true),
		("arista_eos", "! Time: Tue Jan  1 00:00:00 2030   ", true),
		("arista_eos", "!! Time: Tue Jan  1 00:00:00 2030", false),
		("arista_eos", "!!Time: Tue Jan  1 00:00:00 2030", false),
		("arista_eos", "! Timeout 5", false),
		("arista_eos", "! Time", false),
		("arista_eos", "! Time Tue Jan  1 00:00:00 2030", false),
		("arista_eos", "! Times: 5", false),
		("arista_eos", "# Time: Tue Jan  1 00:00:00 2030", false),
		("arista_eos", "x ! Time: Tue Jan  1 00:00:00 2030", false),
		("arista_eos", "Time: Tue Jan  1 00:00:00 2030", false),
		(ProbeDevices.OTHER_FAMILY, "! Time: Tue Jan  1 00:00:00 2030", false),
		(ProbeDevices.NO_FAMILY, "! Time: Tue Jan  1 00:00:00 2030", false),

		// eos.command-header: one exclamation mark, optional white space, the word and a colon, then anything.
		("arista_eos", "! Command: show running-config", true),
		("arista_eos", "!Command: show running-config", true),
		("arista_eos", "!   Command: show running-config", true),
		("arista_eos", "!\tCommand: show running-config", true),
		("ARISTA_EOS", "! Command: show running-config", true),
		("arista_eos", "! COMMAND: show running-config", true),
		("arista_eos", "! command: show running-config", true),
		("arista_eos", "  ! Command: show running-config", true),
		("arista_eos", "\t! Command: show running-config", true),
		("arista_eos", "! Command:", true),
		("arista_eos", "! Command: show running-config   ", true),
		("arista_eos", "!! Command: show running-config", false),
		("arista_eos", "! Commands follow", false),
		("arista_eos", "! Command", false),
		("arista_eos", "! Command show running-config", false),
		("arista_eos", "# Command: show running-config", false),
		("arista_eos", "x ! Command: show running-config", false),
		(ProbeDevices.OTHER_FAMILY, "! Command: show running-config", false),
		(ProbeDevices.NO_FAMILY, "! Command: show running-config", false),

		// eos.startup-config-modified: the sentence with its preposition as a whole word, then anything.
		("arista_eos", "! Startup-config last modified at  Tue Jan  1 00:00:00 2030 by backupsvc", true),
		("arista_eos", "!Startup-config last modified at Tue Jan  1 00:00:00 2030", true),
		("arista_eos", "!   Startup-config last modified at Tue Jan  1 00:00:00 2030", true),
		("ARISTA_EOS", "! Startup-config last modified at Tue Jan  1 00:00:00 2030", true),
		("arista_eos", "! STARTUP-CONFIG LAST MODIFIED AT Tue Jan  1 00:00:00 2030", true),
		("arista_eos", "! startup-config last modified at Tue Jan  1 00:00:00 2030", true),
		("arista_eos", "  ! Startup-config last modified at Tue Jan  1 00:00:00 2030", true),
		("arista_eos", "\t! Startup-config last modified at Tue Jan  1 00:00:00 2030", true),
		("arista_eos", "! Startup-config last modified at", true),
		("arista_eos", "! Startup-config last modified at   ", true),
		("arista_eos", "! Startup-config last modified", false),
		("arista_eos", "! Startup-config last modified attached", false),
		("arista_eos", "! Startup-config is empty", false),
		("arista_eos", "!! Startup-config last modified at Tue Jan  1 00:00:00 2030", false),
		("arista_eos", "! Running-config last modified at Tue Jan  1 00:00:00 2030", false),
		("arista_eos", "# Startup-config last modified at Tue Jan  1 00:00:00 2030", false),
		("arista_eos", "x ! Startup-config last modified at Tue Jan  1 00:00:00 2030", false),
		(ProbeDevices.OTHER_FAMILY, "! Startup-config last modified at Tue Jan  1 00:00:00 2030", false),
		(ProbeDevices.NO_FAMILY, "! Startup-config last modified at Tue Jan  1 00:00:00 2030", false),
	];

	// The replies to "show version", the candidates that a host holding the driver reports for them, and the candidates that a host without the driver reports, as "device type:accuracy" in the order reported. The host without the driver reports what the built-in platforms of the
	// core fingerprint, which is none: the core holds no fingerprint of a vendor, so it never reports this platform or the one of the reply of IOS.
	private static readonly (string Reply, string Candidates, string WithoutTheDriver)[] _replies =
	[
		("Arista DCS-7050TX-64-F\r\nHardware version: 01.01", "arista_eos:90", string.Empty),
		("Arista DCS-7050", "arista_eos:90", string.Empty),
		("Arista vEOS-lab\r\nSoftware image version: 4.28.3M", "arista_eos:90", string.Empty),
		("vEOS", "arista_eos:90", string.Empty),
		("vEOS-lab", "arista_eos:90", string.Empty),
		("Arista vEOS-lab", "arista_eos:90", string.Empty),
		("arista dcs-7050", "arista_eos:90", string.Empty),
		("ARISTA", "arista_eos:90", string.Empty),
		("veos", "arista_eos:90", string.Empty),
		("VEOS", "arista_eos:90", string.Empty),
		("Model: Arista", "arista_eos:90", string.Empty),
		("(Arista)", "arista_eos:90", string.Empty),
		("Arista.", "arista_eos:90", string.Empty),
		("ceos-lab image only", string.Empty, string.Empty),
		("cEOS", string.Empty, string.Empty),
		("Aristan", string.Empty, string.Empty),
		("Aristas", string.Empty, string.Empty),
		("xArista", string.Empty, string.Empty),
		("arista_eos", string.Empty, string.Empty),
		("Arista7050", string.Empty, string.Empty),
		("vEOSx", string.Empty, string.Empty),
		("xvEOS", string.Empty, string.Empty),
		("vEOS2", string.Empty, string.Empty),
		("Cisco IOS", string.Empty, string.Empty),
		("Cisco IOS Software, Version 15.2", string.Empty, string.Empty),
		("Juniper Networks, Inc. vSRX", string.Empty, string.Empty),
		(string.Empty, string.Empty, string.Empty),
	];

	private readonly ManualTimeProvider _time = new();

	/// <summary>Gets one row per line of the table: the device type, the line, and whether a host that added the driver drops it.</summary>
	/// <returns>The rows.</returns>
	public static TheoryData<string, string, bool> ShapeRows()
	{
		TheoryData<string, string, bool> rows = [];
		foreach ((string deviceType, string line, bool dropped) in _rows)
		{
			rows.Add(deviceType, line, dropped);
		}

		return rows;
	}

	/// <summary>Gets the rows of the table that a host that added the driver drops.</summary>
	/// <returns>The rows: the device type and the line.</returns>
	public static TheoryData<string, string> DroppedRows()
	{
		TheoryData<string, string> rows = [];
		foreach ((string deviceType, string line, bool dropped) in _rows)
		{
			if (dropped)
			{
				rows.Add(deviceType, line);
			}
		}

		return rows;
	}

	/// <summary>Gets the replies to <c>show version</c>: the reply, the candidates a host with the driver reports and the candidates a host without it reports.</summary>
	/// <returns>The rows.</returns>
	public static TheoryData<string, string, string> ReplyRows()
	{
		TheoryData<string, string, string> rows = [];
		foreach ((string reply, string candidates, string withoutTheDriver) in _replies)
		{
			rows.Add(reply, candidates, withoutTheDriver);
		}

		return rows;
	}

	private static bool IsFamilyRule(FeatureRecord record) =>
		record.Seam == FeatureSeams.CONFIG_RULE && record.Key.StartsWith("family-volatile-line.", StringComparison.Ordinal);

	private static PlatformDescriptor PlatformOf()
	{
		Assert.True(RegistryOf(static drivers => drivers.AddAristaDriver()).TryGetPlatform(DEVICE_TYPE, out PlatformDescriptor? platform));
		return platform;
	}

	private static PortStateProfile ProfileOfTheDriver()
	{
		Assert.True(PlatformOf().TryGetExtension("port-state", out PortStateProfile? profile));
		return profile;
	}

	private async Task<DeviceTypeDetectionResult> DetectAsync(DeviceDriverRegistry registry, string reply)
	{
		ScriptedDeviceTransport transport = TestSessions.NewTransport(_time, HOST_PROMPT);
		_ = transport.Emit(HOST_PROMPT);
		transport.Responder = write =>
		{
			string command = write.TrimEnd('\r', '\n');
			string output = command == "show version" ? reply : string.Empty;
			return [new ScriptChunk(command + "\r\n" + (output.Length == 0 ? string.Empty : output + "\r\n") + HOST_PROMPT)];
		};

		await using DeviceSession session = await TestSessions.OpenAsync("generic", transport, _time);
		SignatureDeviceTypeDetector detector = new(registry, _time);
		return await detector.DetectAsync(session, null, new DeviceTypeDetectionOptions(), TestSessions.Token);
	}

	private static ConfigNormalizer NormalizerOf(Action<IDriversBuilder>? configure)
	{
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTiller();
		_ = builder.ConfigureDrivers(static drivers => drivers.AddProbeDevices());
		if (configure is not null)
		{
			_ = builder.ConfigureDrivers(configure);
		}

		using ServiceProvider provider = services.BuildServiceProvider();
		return provider.GetRequiredService<ConfigNormalizer>();
	}

	private static ConfigNormalizer NormalizerOfHost(Action<INetTillerBuilder> configure)
	{
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTiller();
		_ = builder.ConfigureDrivers(static drivers => drivers.AddProbeDevices());
		configure(builder);
		using ServiceProvider provider = services.BuildServiceProvider();
		return provider.GetRequiredService<ConfigNormalizer>();
	}

	private static CatalogView CatalogOf(Action<IDriversBuilder> configure)
	{
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureDrivers(configure);
		using ServiceProvider provider = services.BuildServiceProvider();
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();
		return new CatalogView([.. catalog.History], [.. catalog.Effective], [.. catalog.Findings]);
	}

	private sealed record CatalogView(IReadOnlyList<FeatureRecord> History, IReadOnlyList<FeatureRecord> Effective, IReadOnlyList<FeatureFinding> Findings);

	private static DeviceDriverRegistry RegistryOf(Action<IDriversBuilder>? configure)
	{
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTiller();
		if (configure is not null)
		{
			_ = builder.ConfigureDrivers(configure);
		}

		using ServiceProvider provider = services.BuildServiceProvider();
		return provider.GetRequiredService<DeviceDriverRegistry>();
	}
}
