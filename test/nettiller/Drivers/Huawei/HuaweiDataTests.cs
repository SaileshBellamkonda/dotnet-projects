// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Huawei;

/// <summary>
/// Tests of the data that travels with the Huawei drivers: the detection fingerprints of the two platforms, the descriptions of the platforms (names, alias, config family, logins, prompt, terminal, setup, retrieval, configuration mode, rejections, commit, save, timing and
/// template platforms), the port-state profile that the two platforms share, the config family <c>vrp</c> with the two rules that drop the volatile lines of a VRP configuration, and the fact that each of them is in force exactly when the verbs that add the drivers were called.
/// </summary>
/// <remarks>
/// <para>
/// Every expectation is a fixed literal. The fingerprints, the descriptions and the two rules are what the platforms were written from, so a change to one of them is a change to what the platforms recognize, send and hash, and must be made on purpose. Every row of the
/// shape table is a device type, a line and whether the normalizer of a host that added the drivers drops the line; all matching is case-insensitive over one whole line, and a line that is kept loses its trailing white space. The same table is run against a host that did
/// not add the drivers, which keeps every line, and against the normalizer that is made with its public constructor, which knows no vendor data. The hashes of the pinned text are those of the code before the rules moved into this package, computed with the normalizer of that
/// code. The device that the detection tests play is scripted in the test: it prints the reply of <c>display version</c> that the row of the theory asks for.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class HuaweiDataTests
{
	private const string VRP = "huawei";

	private const string ALIAS = "huawei_vrp";

	private const string VRPV8 = "huawei_vrpv8";

	private const string LAST_SAVED = "!Last configuration was saved at 2024-01-02 03:04:05+00:00";

	private const string LAST_UPDATED = "  !Last configuration was updated at 2024-01-02 03:04:05.123";

	private const string STAMP = "2024-01-02 03:04:05";

	private const string STAMP_FRACTION = "2024-01-02 03:04:05.123 +08:00";

	private const string WITH_VOLATILE_LINES = LAST_SAVED + "\n" + STAMP + "\nsysname r1";

	private const string STABLE_LINES = "sysname r1";

	private const string HASHED_TEXT = "#\n sysname HUAWEI\n" + LAST_SAVED + "\n" + STAMP + "\n" + LAST_UPDATED + "\n" + STAMP_FRACTION + "\n#\ninterface GigabitEthernet0/0/1\n description uplink\n#\nreturn";

	private const string HASHED_TEXT_WITHOUT_THE_LINES = "#\n sysname HUAWEI\n#\ninterface GigabitEthernet0/0/1\n description uplink\n#\nreturn";

	// The hash of HASHED_TEXT_WITHOUT_THE_LINES and of HASHED_TEXT where the four volatile lines are dropped, and the hash of HASHED_TEXT where they are kept: computed by the code before the rules moved into this package (the normalizer that knew the rows of
	// the family), once per text.
	private const string LINES_DROPPED = "C14F22FEC6B137FB3D7DB4DF0DFB847DA51D7AA5DE9BE4DD265B7BF596603645";

	private const string LINES_KEPT = "4937A25B4A4F09BC67579994B421A4EDF55E9600F6A50305822778FFD838CB52";

	private const string HOST_OWNER = "Acme.Host";

	// The prompt of a device as a generic session sees it, with the line end before it.
	private const string HOST_PROMPT = "\r\nhost# ";

	private static readonly (string DeviceType, string Line, bool Dropped)[] _rows =
	[
		// vrp.last-configuration: the comment with the time of the last change or save: an exclamation mark directly followed by the words, then the word "at" and anything.
		("huawei", "!Last configuration was saved at 2024-01-02 03:04:05+00:00", true),
		("huawei", "!Last configuration was updated at 2024-01-02 03:04:05+00:00", true),
		("HUAWEI", "!Last configuration was saved at 2024-01-02 03:04:05+00:00", true),
		("huawei_vrp", "!Last configuration was saved at 2024-01-02 03:04:05+00:00", true),
		("huawei_vrpv8", "!Last configuration was saved at 2024-01-02 03:04:05+00:00", true),
		("unknown_device", "!Last configuration was saved at 2024-01-02 03:04:05+00:00", true),
		("huawei", "!LAST CONFIGURATION WAS UPDATED AT 2024-01-02", true),
		("huawei", "  !Last configuration was updated at 2024-01-02 03:04:05.123", true),
		("huawei", "!Last configuration was saved at", true),
		("huawei", "!Last configuration was saved at 2024-01-02 03:04:05   ", true),
		("huawei", "!Last configuration was saved", false),
		("huawei", "!Last configuration was changed at 2024-01-02", false),
		("huawei", "! Last configuration was saved at 2024-01-02", false),
		("huawei", "!Last configuration was saved attention", false),
		("huawei", "x !Last configuration was saved at 2024-01-02", false),
		("huawei", "#Last configuration was saved at 2024-01-02", false),
		("huawei", "!!Last configuration was saved at 2024-01-02 03:04:05+00:00", false),
		("huawei", "!Software Version V200R010C00SPC600", false),
		(ProbeDevices.OTHER_FAMILY, "!Last configuration was saved at 2024-01-02 03:04:05+00:00", false),
		(ProbeDevices.NO_FAMILY, "!Last configuration was saved at 2024-01-02 03:04:05+00:00", false),

		// vrp.timestamp-line: a line that holds only a date, a time, optional fractions of a second (one to three digits) and an optional offset.
		("huawei", "2024-01-02 03:04:05", true),
		("HUAWEI", "2024-01-02 03:04:05", true),
		("huawei_vrp", "2024-01-02 03:04:05", true),
		("huawei_vrpv8", "2024-01-02 03:04:05", true),
		("unknown_device", "2024-01-02 03:04:05", true),
		("huawei", "2024-01-02 03:04:05.1", true),
		("huawei", "2024-01-02 03:04:05.12", true),
		("huawei", "2024-01-02 03:04:05.123", true),
		("huawei", "2024-01-02 03:04:05+08:00", true),
		("huawei", "2024-01-02 03:04:05-05:30", true),
		("huawei", "2024-01-02 03:04:05 +08:00", true),
		("huawei", "2024-01-02 03:04:05.123 +08:00", true),
		("huawei", "2024-01-02 03:04:05.123+08:00", true),
		("huawei", "  2024-01-02 03:04:05  ", true),
		("huawei", "2024-01-02 03:04:05.1234", false),
		("huawei", "2024-01-02 03:04:05  +08:00", false),
		("huawei", "2024-01-02 03:04:05 +08", false),
		("huawei", "2024-01-02 03:04:05 uptime", false),
		("huawei", "2024-01-02T03:04:05", false),
		("huawei", "2024-01-02 03:04:05Z", false),
		("huawei", "2024/01/02 03:04:05", false),
		("huawei", "2024-01-02 03:04:05.123456789", false),
		("huawei", "sysname 2024-01-02", false),
		("huawei", "2024-01-02 is a date", false),
		("huawei", "2024-1-2 03:04:05", false),
		("huawei", "24-01-02 03:04:05", false),
		("huawei", "x 2024-01-02 03:04:05", false),
		(ProbeDevices.OTHER_FAMILY, "2024-01-02 03:04:05", false),
		(ProbeDevices.NO_FAMILY, "2024-01-02 03:04:05", false),
	];

	// The replies to "display version" and the candidates that a host holding both drivers reports for them, as "device type:accuracy" in the order reported. VRPv8 prints the short banner of VRP, so a version 8 reply is reported by both platforms, the specific one first.
	private static readonly (string Reply, string Candidates)[] _replies =
	[
		("Huawei Versatile Routing Platform Software\r\nVRP (R) software, Version 5.170 (S5720 V200R011C10SPC600)", "huawei:75"),
		("VRP (R) software, Version 5.170 (S5720 V200R011C10SPC600)", "huawei:75"),
		("Huawei Versatile Routing Platform Software", "huawei:75"),
		("huawei versatile routing platform software", "huawei:75"),
		("VRP (R) SOFTWARE, VERSION 5.130", "huawei:75"),
		("vrp (r) software, version 5.130", "huawei:75"),
		("VRP (R) software, Version 8.180 (CE6850 V200R019C10SPC800)", "huawei_vrpv8:90,huawei:75"),
		("Huawei Versatile Routing Platform Software\r\nVRP (R) software, Version 8.150 (CE12800 V200R005C10SPC607B607)", "huawei_vrpv8:90,huawei:75"),
		("VRP (R) software, Version 8", "huawei_vrpv8:90,huawei:75"),
		("VRP (R) software, Version 8.", "huawei_vrpv8:90,huawei:75"),
		("vrp (r) software, version 8.1", "huawei_vrpv8:90,huawei:75"),
		("VRP (R) software, Version 80.1", "huawei:75"),
		("VRP (R) software, Version 18.1", "huawei:75"),
		("VRP (R) software, Version 88", "huawei:75"),
		("VRP (R) software,  Version 8.1", "huawei:75"),
		("VRP (R) software, Version  8.1", "huawei:75"),
		("VRP (R) software Version 8.1", "huawei:75"),
		("VRP software, Version 8.1", ""),
		("Huawei Versatile Routing Platform", ""),
		("Huawei Routing Platform Software", ""),
		("VRP R software, Version 5.170", ""),
		("Cisco IOS Software, Version 15.2", ""),
		("Version 8.180", ""),
	];

	private readonly ManualTimeProvider _time = new();

	/// <summary>Gets one row per line of the table: the device type, the line, and whether a host that added the drivers drops it.</summary>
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

	/// <summary>Gets the rows of the table that a host that added the drivers drops.</summary>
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

	/// <summary>Gets the replies to <c>display version</c>: the reply and the candidates a host with both drivers reports.</summary>
	/// <returns>The rows.</returns>
	public static TheoryData<string, string> ReplyRows()
	{
		TheoryData<string, string> rows = [];
		foreach ((string reply, string candidates) in _replies)
		{
			rows.Add(reply, candidates);
		}

		return rows;
	}

	private static bool IsFamilyRule(FeatureRecord record) =>
		record.Seam == FeatureSeams.CONFIG_RULE && record.Key.StartsWith("family-volatile-line.", StringComparison.Ordinal);

	private static PlatformDescriptor PlatformOf(string key)
	{
		Assert.True(RegistryOf(static drivers => drivers.AddHuaweiDrivers()).TryGetPlatform(key, out PlatformDescriptor? platform));
		return platform;
	}

	private static PortStateProfile ProfileOf(string key)
	{
		Assert.True(PlatformOf(key).TryGetExtension("port-state", out PortStateProfile? profile));
		return profile;
	}

	private async Task<DeviceTypeDetectionResult> DetectAsync(DeviceDriverRegistry registry, string reply)
	{
		ScriptedDeviceTransport transport = TestSessions.NewTransport(_time, HOST_PROMPT);
		_ = transport.Emit(HOST_PROMPT);
		transport.Responder = write =>
		{
			string command = write.TrimEnd('\r', '\n');
			string output = command == "display version" ? reply : string.Empty;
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
