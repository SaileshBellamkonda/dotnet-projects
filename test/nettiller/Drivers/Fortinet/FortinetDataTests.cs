// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Fortinet;

/// <summary>
/// Tests of the data that travels with the Fortinet driver: the detection fingerprint, the description of the platform, the port-state profile, the config family <c>fortios</c> with the two rules that drop the header comments a configuration file starts with, and
/// the fact that each of them is in force exactly when the verb that adds the driver was called and is gone, or never was there, when it was not.
/// </summary>
/// <remarks>
/// <para>
/// Every expectation is a fixed literal. The fingerprint, the description and the two rules are what the platform was written from, so a change to one of them is a change to what the platform recognizes, sends and hashes, and must be made on purpose. Every row of the
/// shape table is a device type, a line and whether the normalizer of a host that added the driver drops the line; all matching is case-insensitive over one whole line, and a line that is kept loses its trailing white space. The model, build and user in the
/// lines are synthetic. The same table is run against a host that did not add the driver, which keeps every line, and against the normalizer that is made with its public constructor, which knows no vendor data. The hashes of the pinned text are those of the code
/// before the rules moved into this package. The device that the detection tests play is scripted in the test: it prints the reply of <c>get system status</c> that the row of the theory asks for.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class FortinetDataTests
{
	private const string DEVICE_TYPE = "fortinet";

	private const string VERSION_HEADER = "#config-version=FGVM64-7.0.5-FW-build0304-220318:opmode=0:vdom=0:user=admin";

	private const string FILE_VER_HEADER = "#conf_file_ver=1234567890123456";

	private const string BOTH_HEADERS = VERSION_HEADER + "\n" + FILE_VER_HEADER + "\nconfig system global\n    set hostname \"FGT-01\"\nend";

	private const string BOTH_HEADERS_WITH_AN_UPTIME_LINE = VERSION_HEADER + "\n" + FILE_VER_HEADER + "\n# uptime 12 days\nconfig system global\nend";

	private const string STABLE_LINES = "config system global\n    set hostname \"FGT-01\"\nend";

	private const string HASHED_TEXT = "#config-version=FGVM64-7.0.5-FW-build0304-220318:opmode=0:vdom=0:user=admin\n#CONF_FILE_VER=1234567890123456\n  #Config-Version=FGT60F-7.2.4-FW-build1396-230202:opmode=0:vdom=0:user=backup\nconfig system global\n    set hostname \"FGT-01\"\nend\nconfig system interface\n    edit \"port1\"\n        set alias \"uplink\"\n    next\nend";

	private const string COMMENTS_DROPPED = "FC63E5F43767FA84ECB48CB4D9D8E6E7EA7D791901BEC80410194694E37DAEA5";

	private const string COMMENTS_KEPT = "54049E4C66F5BAB9992C2859CD41F9A6B2D81DE7C418FD70AA38FC744C082D4F";

	private const string HOST_OWNER = "Acme.Host";

	// The prompt of a device as a generic session sees it, with the line end before it.
	private const string HOST_PROMPT = "\r\nhost# ";

	// The fixed text of the problem that a profile added for a platform whose description holds one gets.
	private const string HELD_TEXT = "The description of the platform holds an entry under this key, so this call changed nothing. Update the extension to replace the entry.";

	private static readonly (string DeviceType, string Line, bool Dropped)[] _rows =
	[
		// fortios.config-version: the comment with the model, build and user: a number sign directly followed by the word, a minus sign and an equals sign, then anything.
		("fortinet", "#config-version=FGT00X-7.0.0-FW-build0000-300101:opmode=1:vdom=0:user=backupsvc", true),
		("FORTINET", "#config-version=FGT00X-7.0.0-FW-build0000-300101:opmode=1:vdom=0:user=backupsvc", true),
		("fortinet", "#CONFIG-VERSION=FGT00X-7.0.0-FW-build0000-300101", true),
		("fortinet", "#Config-Version=FGT00X-7.0.0-FW-build0000-300101", true),
		("fortinet", "  #config-version=FGT00X-7.0.0", true),
		("fortinet", "#config-version=", true),
		("fortinet", "#config-version=FGT00X-7.0.0   ", true),
		("fortinet", "# config-version=FGT00X-7.0.0", false),
		("fortinet", "##config-version=FGT00X-7.0.0", false),
		("fortinet", "#config-version FGT00X-7.0.0", false),
		("fortinet", "#config_version=FGT00X-7.0.0", false),
		("fortinet", "x #config-version=FGT00X-7.0.0", false),
		("fortinet", "set comment #config-version=1", false),
		("fortinet", "#buildno=0000", false),
		(ProbeDevices.OTHER_FAMILY, "#config-version=FGT00X-7.0.0", false),
		(ProbeDevices.NO_FAMILY, "#config-version=FGT00X-7.0.0", false),

		// fortios.conf-file-ver: the comment with the version number of the configuration file: a number sign directly followed by the word with underscores and an equals sign, then anything, the value may be empty.
		("fortinet", "#conf_file_ver=100000000000001", true),
		("FORTINET", "#conf_file_ver=100000000000001", true),
		("fortinet", "#CONF_FILE_VER=100000000000001", true),
		("fortinet", "#Conf_File_Ver=1", true),
		("fortinet", "#conf_file_ver=", true),
		("fortinet", "  #conf_file_ver=1  ", true),
		("fortinet", "# conf_file_ver=1", false),
		("fortinet", "#conf-file-ver=1", false),
		("fortinet", "#conf_file_ver 1", false),
		("fortinet", "x #conf_file_ver=1", false),
		("fortinet", "#global_vdom=1", false),
		(ProbeDevices.OTHER_FAMILY, "#conf_file_ver=1", false),
		(ProbeDevices.NO_FAMILY, "#conf_file_ver=1", false),
	];

	private static readonly (string Reply, bool Identified)[] _replies =
	[
		("Version: FortiOS-VM64 v7.2.5,build1517", true),
		("Version: FortiGate-VM64 v7.2.5,build1517", true),
		("Version: FortiGate-VM64-KVM v7.2.5,build1517,230731 (GA.F)", true),
		("version: fortigate-vm64 v7.2.5", true),
		("VERSION: FORTIOS-VM64 V7.2.5", true),
		("Hostname: FGT-01\r\nVersion: FortiGate-60F v7.0.5,build0304", true),
		("FortiGate", true),
		("FortiOS", true),
		("Version: FortiWiFi-60E v6.4.9,build1137", false),
		("Version: FortiProxy-VM64 v7.0.5", false),
		("Version: FortiAnalyzer-VM64 v7.0.5", false),
		("Version: FortiSwitch-124E v7.0.5", false),
		("Fortinet", false),
		("Forti Gate", false),
		("FortiGat", false),
		("Forti-OS", false),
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

	/// <summary>Gets the replies to <c>get system status</c>: the reply and whether it identifies FortiOS.</summary>
	/// <returns>The rows.</returns>
	public static TheoryData<string, bool> ReplyRows()
	{
		TheoryData<string, bool> rows = [];
		foreach ((string reply, bool identified) in _replies)
		{
			rows.Add(reply, identified);
		}

		return rows;
	}

	/// <summary>
	/// Verifies the fingerprint of the platform with fixed literals: one signature, the reply to <c>get system status</c> read as a command reply, matched without regard to letter case, with the product name of the firewall and the product name of the operating system
	/// as alternatives, at the priority of a fingerprint that only the platform prints.
	/// </summary>
	[Fact]
	public void Detection_OfThePlatform_HoldsTheStatusReplySignature()
	{
		// Arrange
		DeviceDriverRegistry registry = RegistryOf(static drivers => drivers.AddFortinetDriver());

		// Act
		bool described = registry.TryGetPlatform(DEVICE_TYPE, out PlatformDescriptor? platform);

		// Assert
		Assert.True(described);
		DetectionSignature status = Assert.Single(platform!.Detection);
		Assert.Equal(DetectionSource.Command, status.Source);
		Assert.Equal("get system status", status.Command);
		Assert.Equal("FortiGate|FortiOS", status.Pattern);
		Assert.Equal(RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, status.Options);
		Assert.Equal(90, status.Priority);
	}

	/// <summary>
	/// Verifies that the description of the platform names it <c>fortinet</c>, gives it no alias, names the config family of the platform (<c>fortios</c>, so the family is the one of this platform and not every family), and accepts the one login that a FortiOS device
	/// offers: the login of the transport, with no dialog in the session.
	/// </summary>
	[Fact]
	public void Descriptor_OfThePlatform_HasTheNameNoAliasTheFamilyAndTheLogin()
	{
		// Arrange
		DeviceDriverRegistry registry = RegistryOf(static drivers => drivers.AddFortinetDriver());

		// Act
		bool described = registry.TryGetPlatform(DEVICE_TYPE, out PlatformDescriptor? platform);

		// Assert
		Assert.True(described);
		Assert.Equal("fortinet", platform!.Name);
		Assert.Empty(platform.Aliases);
		Assert.Equal("fortios", platform.ConfigFamily.Name);
		Assert.NotEqual(ConfigFamilyId.All, platform.ConfigFamily);
		Assert.Equal([TransportLoginStyle.TransportAuthenticated], platform.AcceptedLogins);
		Assert.Null(platform.DialogLogin);
	}

	/// <summary>
	/// Verifies the prompt, the logout and the retrieval of the platform with fixed literals: the two terminators with no pattern of their own and no mode rule, the logout command, and the one command that reads the running configuration with none for a startup
	/// configuration.
	/// </summary>
	[Fact]
	public void Descriptor_OfThePlatform_HasThePromptTerminatorsTheLogoutAndTheRunningCommand()
	{
		// Arrange
		DeviceDriverRegistry registry = RegistryOf(static drivers => drivers.AddFortinetDriver());

		// Act
		bool described = registry.TryGetPlatform(DEVICE_TYPE, out PlatformDescriptor? platform);

		// Assert
		Assert.True(described);
		Assert.Equal(["#", "$"], platform!.Prompt.Terminators);
		Assert.Null(platform.Prompt.Pattern);
		Assert.Empty(platform.Prompt.Modes);
		Assert.Equal("exit", platform.Terminal.LogoutCommand);
		Assert.Equal("show full-configuration", platform.Retrieval.RunningCommand);
		Assert.Null(platform.Retrieval.StartupCommand);
		Assert.Empty(platform.Setup);
		Assert.Empty(platform.ErrorPatterns);
	}

	/// <summary>
	/// Verifies that the port-state profile of the platform comes with the driver: a host that added the driver reads it from the registry, with the status command, the three diagnostic commands, no command that changes the state, no pattern of the state and the flags of
	/// a platform that cannot be remediated, and a host that did not add the driver, or removed it again, has none.
	/// </summary>
	[Fact]
	public void PortStateProfile_OfTheDriver_IsInTheRegistryOfAHostThatAddedItAndOnlyThere()
	{
		// Act
		ResolvedPortStateProfile? added = RegistryOf(static drivers => drivers.AddFortinetDriver()).GetPortStateProfile(DEVICE_TYPE);
		ResolvedPortStateProfile? never = RegistryOf(null).GetPortStateProfile(DEVICE_TYPE);
		ResolvedPortStateProfile? removed = RegistryOf(static drivers => drivers.AddFortinetDriver().RemoveFortinetDriver()).GetPortStateProfile(DEVICE_TYPE);

		// Assert
		Assert.NotNull(added);
		Assert.Equal("get system interface physical {interface}", added.Profile.StatusCommand);
		Assert.Equal(
			[
				"get system interface physical {interface}",
				"diagnose hardware deviceinfo nic {interface}",
			],
			added.Profile.DiagnosticCommands);
		Assert.Empty(added.Profile.ShutdownCommands);
		Assert.Empty(added.Profile.NoShutdownCommands);
		Assert.Empty(added.Profile.AdminDownPatterns);
		Assert.Empty(added.Profile.OperUpPatterns);
		Assert.Empty(added.Profile.OperDownPatterns);
		Assert.Empty(added.Profile.NotFoundPatterns);
		Assert.Null(added.Profile.NamePattern);
		// The remediation flag is not asserted on its own: a profile that claims remediation without a command that changes the state is refused when the description is built, so the flag cannot differ from false while the lists above are empty.
		Assert.False(added.Profile.RequiresExplicitAllow);
		Assert.False(added.CommitAfter);
		Assert.False(added.SharedCandidate);
		Assert.Null(never);
		Assert.Null(removed);
	}

	/// <summary>
	/// Verifies that the profile is part of the description of the platform and not an attachment of the verb: the description holds the entry under the key of the port-state profile, so a host that replaces the profile with the update verb of the profiles package
	/// finds one to replace.
	/// </summary>
	[Fact]
	public void PortStateProfile_OfTheDriver_IsAnEntryOfTheDescriptionOfThePlatform()
	{
		// Arrange
		DeviceDriverRegistry registry = RegistryOf(static drivers => drivers.AddFortinetDriver());

		// Act
		bool described = registry.TryGetPlatform(DEVICE_TYPE, out PlatformDescriptor? platform);

		// Assert
		Assert.True(described);
		Assert.True(platform!.Extensions.ContainsKey("port-state"));
		Assert.True(platform.TryGetExtension("port-state", out PortStateProfile? profile));
		Assert.Equal("get system interface physical {interface}", profile.StatusCommand);
	}

	/// <summary>
	/// Verifies that a host that adds a port-state profile for the platform while the driver is registered gets a start-up problem and no change, because the description of the platform already holds a profile, and that the update verb of the profiles package replaces
	/// the profile without a problem: the one finding, unfiltered, is the problem with the fixed text under the owner of the profiles package, it is the one open problem, the options of the container refuse to start with its text, and the profile read from the registry
	/// stays the one of the driver; with the update verb there is no finding and the read profile is the replacement.
	/// </summary>
	[Fact]
	public void AddPortStateProfile_ForThePlatformOfTheDriver_IsAStartupProblemAndTheUpdateVerbReplacesTheProfile()
	{
		// Arrange
		PortStateProfile held = ProfileOfTheDriver();
		PortStateProfile replacement = held with { EmptyReplyIsNotFound = true };
		ServiceCollection added = new();
		_ = added.AddNetTiller().ConfigureDrivers(drivers => drivers.AddFortinetDriver().AddPortStateProfile(DEVICE_TYPE, replacement));
		ServiceCollection updated = new();
		_ = updated.AddNetTiller().ConfigureDrivers(drivers => drivers.AddFortinetDriver().UpdatePortStateProfile(DEVICE_TYPE, replacement));
		using ServiceProvider addedProvider = added.BuildServiceProvider();
		using ServiceProvider updatedProvider = updated.BuildServiceProvider();
		FeatureCatalog addedCatalog = addedProvider.GetRequiredService<FeatureCatalog>();
		FeatureCatalog updatedCatalog = updatedProvider.GetRequiredService<FeatureCatalog>();

		// Act
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => addedProvider.GetRequiredService<IOptions<NetTillerOptions>>().Value);
		_ = updatedProvider.GetRequiredService<IOptions<NetTillerOptions>>().Value;

		// Assert
		FeatureFinding problem = new(FeatureSeams.PLATFORM_DATA, "extension.fortinet.port-state", null, FeatureSeverity.Problem, HELD_TEXT, "GoldBull.NetTiller.Profiles");
		Assert.Equal([problem], addedCatalog.Findings);
		Assert.Equal([problem], addedCatalog.OpenProblems);
		Assert.Equal(["NetTiller feature problem on the seam 'platform-data' (key 'extension.fortinet.port-state'): " + HELD_TEXT], failure.Failures);
		Assert.False(addedProvider.GetRequiredService<DeviceDriverRegistry>().GetPortStateProfile(DEVICE_TYPE)!.Profile.EmptyReplyIsNotFound);
		Assert.Empty(updatedCatalog.Findings);
		Assert.Empty(updatedCatalog.OpenProblems);
		Assert.True(updatedProvider.GetRequiredService<DeviceDriverRegistry>().GetPortStateProfile(DEVICE_TYPE)!.Profile.EmptyReplyIsNotFound);
	}

	/// <summary>
	/// Verifies the detection end to end for each reply to <c>get system status</c> of the table: the registry of a host that added the driver reports FortiOS at the accuracy of a fingerprint that only the platform prints for the replies that identify it and no candidate
	/// for the look-alikes, and the registry of a host that did not add it reports no candidate for any of them, because the detector reads the fingerprints from the descriptions of the registry only.
	/// </summary>
	/// <param name="reply">The reply of the device to <c>get system status</c>.</param>
	/// <param name="identified">Whether the reply identifies FortiOS.</param>
	/// <returns>A task that completes when the checks are done.</returns>
	[Theory]
	[MemberData(nameof(ReplyRows))]
	public async Task Detect_AReplyToGetSystemStatus_IsReportedAsFortiOsOnlyByAHostThatAddedTheDriver(string reply, bool identified)
	{
		// Arrange
		DeviceDriverRegistry with = RegistryOf(static drivers => drivers.AddFortinetDriver());
		DeviceDriverRegistry without = RegistryOf(null);

		// Act
		DeviceTypeDetectionResult found = await DetectAsync(with, reply);
		DeviceTypeDetectionResult missed = await DetectAsync(without, reply);

		// Assert
		Assert.Equal(identified ? [new DeviceTypeMatch("fortinet", 90)] : [], found.Candidates);
		Assert.Equal(identified, found.BestMatch == "fortinet");
		Assert.Empty(missed.Candidates);
		Assert.NotEqual("fortinet", missed.BestMatch);
	}

	private static bool IsFamilyRule(FeatureRecord record) =>
		record.Seam == FeatureSeams.CONFIG_RULE && record.Key.StartsWith("family-volatile-line.", StringComparison.Ordinal);

	private static PortStateProfile ProfileOfTheDriver()
	{
		DeviceDriverRegistry registry = RegistryOf(static drivers => drivers.AddFortinetDriver());
		Assert.True(registry.TryGetPlatform(DEVICE_TYPE, out PlatformDescriptor? platform));
		Assert.True(platform.TryGetExtension("port-state", out PortStateProfile? profile));
		return profile;
	}

	private async Task<DeviceTypeDetectionResult> DetectAsync(DeviceDriverRegistry registry, string reply)
	{
		ScriptedDeviceTransport transport = TestSessions.NewTransport(_time, HOST_PROMPT);
		_ = transport.Emit(HOST_PROMPT);
		transport.Responder = write =>
		{
			string command = write.TrimEnd('\r', '\n');
			string output = command == "get system status" ? reply : string.Empty;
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
