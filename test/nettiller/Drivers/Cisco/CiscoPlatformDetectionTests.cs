// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <summary>
/// Tests of the detection fingerprints that travel with the Cisco drivers: the one signature of each of the four platforms (the command, the pattern, the options and the priority), the detection that reads the reply to <c>show version</c> end to end through the signature
/// detector, positive and negative for each platform (each banner of the other three platforms, the look-alikes that a boundary of a pattern must refuse, and the letter case), the order of the candidates when two platforms match, and the fact that the fingerprints come with
/// the verbs that add the drivers and go with the verbs that remove them.
/// </summary>
/// <remarks>
/// <para>
/// Every expectation is a fixed literal. The fingerprints are what the platforms were written from, so a change to one of them is a change to what the platforms recognize and must be made on purpose. The device that the detection tests play is scripted in the test: it
/// prints the reply of <c>show version</c> that the row of the theory asks for and an empty reply to every other command.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CiscoPlatformDetectionTests
{
	private const string FINGERPRINT_COMMAND = "show version";

	// The prompt of a device as a generic session sees it, with the line end before it.
	private const string HOST_PROMPT = "\r\nhost# ";

	private const string IOS_PATTERN = @"Cisco (?:Internetwork Operating System|IOS(?: XE)?) Software";

	private const string XR_PATTERN = @"Cisco IOS XR";

	private const string NXOS_PATTERN = @"Cisco Nexus Operating System|\bNX-OS\b";

	private const string ASA_PATTERN = @"Cisco Adaptive Security Appliance|\bCisco ASA\b";

	// The replies to "show version" and the candidates that a host holding the four drivers reports for them, as "device type:accuracy" in the order reported.
	private static readonly (string Reply, string Candidates)[] _replies =
	[
		// IOS and IOS XE: the two spellings of the classic banner and the one of IOS XE, in any letter case.
		("Cisco IOS Software, C2960X Software (C2960X-UNIVERSALK9-M), Version 15.2(7)E3, RELEASE SOFTWARE (fc2)", "cisco_ios:90"),
		("Cisco Internetwork Operating System Software\r\nIOS (tm) 3600 Software (C3640-JS-M), Version 12.2(10b)", "cisco_ios:90"),
		("Cisco IOS XE Software, Version 16.09.04", "cisco_ios:90"),
		("cisco ios software, version 15.2", "cisco_ios:90"),
		("CISCO IOS XE SOFTWARE", "cisco_ios:90"),
		("Cisco IOS", ""),
		("Cisco IOS-XE Software", ""),
		("Cisco  IOS Software", ""),
		("Cisco IOSv Software", ""),
		("IOS Software, Version 15.2", ""),

		// IOS XR: the name of the system, which the banner of IOS never holds.
		("Cisco IOS XR Software (Cisco ASR9K Series), Version 6.1.2", "cisco_xr:90"),
		("cisco ios xr", "cisco_xr:90"),
		("Cisco IOS XRv 9000", "cisco_xr:90"),
		("IOS XR Software", ""),
		("Cisco IOS  XR", ""),

		// NX-OS: the long name, and the short name as a word of its own.
		("Cisco Nexus Operating System (NX-OS) Software\r\nTAC support: http://www.cisco.com/tac", "cisco_nxos:90"),
		("Nexus 9000 NX-OS 9.3(5)", "cisco_nxos:90"),
		("nx-os", "cisco_nxos:90"),
		("NX-OS: version 9.3(5)", "cisco_nxos:90"),
		("UNX-OSX", ""),
		("NX-OSX", ""),
		("ANX-OS", ""),
		("Cisco Nexus", ""),
		("NXOS", ""),

		// The ASA: the long name, and the short name as two words that end on a boundary.
		("Cisco Adaptive Security Appliance Software Version 9.12(3)", "cisco_asa:90"),
		("Cisco ASA 5506-X", "cisco_asa:90"),
		("cisco asa", "cisco_asa:90"),
		("Cisco ASA", "cisco_asa:90"),
		("Cisco ASAv", ""),
		("XCisco ASA", ""),
		("Cisco Adaptive Security", ""),

		// The banners of other vendors and of nothing.
		("Juniper Networks JUNOS Software Release", ""),
		("Cisco Systems, Inc.", ""),
		("Version 15.2", ""),
		("", ""),
	];

	private readonly ManualTimeProvider _time = new();

	/// <summary>Gets the replies to <c>show version</c>: the reply and the candidates a host with the four drivers reports.</summary>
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

	/// <summary>
	/// Verifies the fingerprint of each platform with fixed literals: one signature, the reply to <c>show version</c> read as a command reply, matched without regard to letter case and culture, at the priority of a fingerprint that only the platform prints, which is
	/// strictly above the priority of a fingerprint that platforms share.
	/// </summary>
	/// <param name="key">The key of the platform.</param>
	/// <param name="pattern">The pattern of the signature.</param>
	[Theory]
	[InlineData("cisco_ios", IOS_PATTERN)]
	[InlineData("cisco_xr", XR_PATTERN)]
	[InlineData("cisco_nxos", NXOS_PATTERN)]
	[InlineData("cisco_asa", ASA_PATTERN)]
	public void Detection_OfThePlatforms_HoldsTheShowVersionSignatureAtTheSpecificPriority(string key, string pattern)
	{
		// Arrange
		DeviceDriverRegistry registry = RegistryOf(static drivers => drivers.AddCiscoDrivers());

		// Act
		bool described = registry.TryGetPlatform(key, out PlatformDescriptor? platform);

		// Assert
		Assert.True(described);
		DetectionSignature signature = Assert.Single(platform!.Detection);
		Assert.Equal(DetectionSource.Command, signature.Source);
		Assert.Equal("show version", signature.Command);
		Assert.Equal(pattern, signature.Pattern);
		Assert.Equal(RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, signature.Options);
		Assert.Equal(90, signature.Priority);
		Assert.Equal(90, DetectionSignature.SPECIFIC_PRIORITY);
		Assert.Equal(75, DetectionSignature.SHARED_PRIORITY);
		Assert.True(signature.Priority > DetectionSignature.SHARED_PRIORITY);
	}

	/// <summary>
	/// Verifies that the aliases of IOS resolve to the platform that holds the fingerprint of IOS: the one description is registered under three keys.
	/// </summary>
	[Fact]
	public void Detection_OfTheAliasesOfIos_IsTheOneOfThePlatform()
	{
		// Arrange
		DeviceDriverRegistry registry = RegistryOf(static drivers => drivers.AddCiscoDrivers());

		// Act
		bool platformDescribed = registry.TryGetPlatform("cisco_ios", out PlatformDescriptor? platform);
		bool xeDescribed = registry.TryGetPlatform("cisco_xe", out PlatformDescriptor? viaXe);
		bool wlcDescribed = registry.TryGetPlatform("cisco_ioswlc", out PlatformDescriptor? viaWlc);

		// Assert
		Assert.True(platformDescribed);
		Assert.True(xeDescribed);
		Assert.True(wlcDescribed);
		Assert.Same(platform, viaXe);
		Assert.Same(platform, viaWlc);
		Assert.Equal(IOS_PATTERN, Assert.Single(viaXe!.Detection).Pattern);
	}

	/// <summary>
	/// Verifies the detection end to end for each reply to <c>show version</c> of the table: the registry of a host that added the four drivers reports the platform that the reply identifies, with the accuracy of the fingerprint, and no candidate for the look-alikes and
	/// for the banners of other vendors, and the registry of a host that did not add the drivers reports no candidate for any of them, because the detector reads the fingerprints from the descriptions of the registry only.
	/// </summary>
	/// <param name="reply">The reply of the device to <c>show version</c>.</param>
	/// <param name="candidates">The candidates as "device type:accuracy", comma separated, in the order reported; empty for none.</param>
	/// <returns>A task that completes when the checks are done.</returns>
	[Theory]
	[MemberData(nameof(ReplyRows))]
	public async Task Detect_AReplyToShowVersion_IsReportedOnlyByAHostThatAddedTheDrivers(string reply, string candidates)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(reply);
		ArgumentNullException.ThrowIfNull(candidates);
		DeviceDriverRegistry with = RegistryOf(static drivers => drivers.AddCiscoDrivers());
		DeviceDriverRegistry without = RegistryOf(null);

		// Act
		DeviceTypeDetectionResult found = await DetectAsync(with, reply);
		DeviceTypeDetectionResult missed = await DetectAsync(without, reply);

		// Assert
		Assert.Equal(candidates, string.Join(',', found.Candidates.Select(static candidate => $"{candidate.DeviceType}:{candidate.Accuracy}")));
		Assert.Equal(candidates.Length == 0 ? null : candidates[..candidates.IndexOf(':', StringComparison.Ordinal)], found.BestMatch);
		Assert.Empty(missed.Candidates);
		Assert.DoesNotContain("cisco", missed.BestMatch ?? string.Empty, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that each fingerprint comes with the verb of its own driver: a host that added one driver reports its platform for the banner of that platform and nothing for the banners of the other three, whatever the driver is that it did not add.
	/// </summary>
	/// <param name="verb">The name of the add verb.</param>
	/// <param name="expected">The candidate that the host reports for each of the four banners, in the order IOS, IOS XR, NX-OS, ASA, as "device type:accuracy" or empty, separated by semicolons.</param>
	/// <returns>A task that completes when the checks are done.</returns>
	[Theory]
	[InlineData("AddCiscoIosDriver", "cisco_ios:90;;;")]
	[InlineData("AddCiscoXrDriver", ";cisco_xr:90;;")]
	[InlineData("AddCiscoNxosDriver", ";;cisco_nxos:90;")]
	[InlineData("AddCiscoAsaDriver", ";;;cisco_asa:90")]
	public async Task Detect_TheFourBanners_AreReportedByTheHostThatAddedTheDriverOfThePlatformOnly(string verb, string expected)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(expected);
		string[] banners =
		[
			"Cisco IOS Software, Version 15.2(7)E3",
			"Cisco IOS XR Software, Version 6.1.2",
			"Cisco Nexus Operating System (NX-OS) Software",
			"Cisco Adaptive Security Appliance Software Version 9.12(3)",
		];
		DeviceDriverRegistry registry = RegistryOf(drivers => AddByName(drivers, verb));

		// Act
		List<string> reported = [];
		foreach (string banner in banners)
		{
			DeviceTypeDetectionResult result = await DetectAsync(registry, banner);
			reported.Add(string.Join(',', result.Candidates.Select(static candidate => $"{candidate.DeviceType}:{candidate.Accuracy}")));
		}

		// Assert
		Assert.Equal(expected, string.Join(';', reported));
	}

	/// <summary>
	/// Verifies that a reply that two fingerprints match is reported by both platforms at the same accuracy: the priority is the same for the four, so none of them outranks another, and the one best match is one of the two.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task Detect_ABannerThatTwoFingerprintsMatch_IsReportedByBothAtTheSameAccuracy()
	{
		// Arrange
		DeviceDriverRegistry registry = RegistryOf(static drivers => drivers.AddCiscoDrivers());

		// Act
		DeviceTypeDetectionResult result = await DetectAsync(registry, "Cisco IOS Software, Version 15.2\r\nCisco IOS XR Software, Version 6.1.2");

		// Assert
		Assert.Equal(["cisco_ios:90", "cisco_xr:90"], result.Candidates.Select(static candidate => $"{candidate.DeviceType}:{candidate.Accuracy}").Order(StringComparer.Ordinal));
		Assert.True(result.BestMatch is "cisco_ios" or "cisco_xr");
	}

	/// <summary>
	/// Verifies that the fingerprints go with the drivers: no platform of a host without the drivers carries one of the four patterns, the keys of the platforms that were added are the only ones that do (the aliases of IOS too, which resolve to the same platform), and a host
	/// that removed the drivers again has none.
	/// </summary>
	/// <param name="sequence">The name of the verb sequence.</param>
	/// <param name="holderList">The keys that hold a fingerprint of the package, separated by commas, in the order of the keys of the registry; empty for none.</param>
	[Theory]
	[InlineData("none", "")]
	[InlineData("ios", "cisco_ios,cisco_ioswlc,cisco_xe")]
	[InlineData("xr", "cisco_xr")]
	[InlineData("nxos", "cisco_nxos")]
	[InlineData("asa", "cisco_asa")]
	[InlineData("all", "cisco_asa,cisco_ios,cisco_ioswlc,cisco_nxos,cisco_xe,cisco_xr")]
	[InlineData("all-then-removed", "")]
	[InlineData("all-minus-xr", "cisco_asa,cisco_ios,cisco_ioswlc,cisco_nxos,cisco_xe")]
	public void TheDrivers_ThenRemove_PutTheFingerprintsInThePlatformsAndTakeThemOutAgain(string sequence, string holderList)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(holderList);
		string[] expected = holderList.Length == 0 ? [] : holderList.Split(',');
		Action<IDriversBuilder>? configure = sequence switch
		{
			"none" => null,
			"ios" => static drivers => drivers.AddCiscoIosDriver(),
			"xr" => static drivers => drivers.AddCiscoXrDriver(),
			"nxos" => static drivers => drivers.AddCiscoNxosDriver(),
			"asa" => static drivers => drivers.AddCiscoAsaDriver(),
			"all" => static drivers => drivers.AddCiscoDrivers(),
			"all-then-removed" => static drivers => drivers.AddCiscoDrivers().RemoveCiscoDrivers(),
			"all-minus-xr" => static drivers => drivers.AddCiscoDrivers().RemoveCiscoXrDriver(),
			_ => throw new ArgumentOutOfRangeException(nameof(sequence), sequence, "Unknown sequence."),
		};

		// Act
		DeviceDriverRegistry registry = RegistryOf(configure);
		string[] holders = [.. registry.DeviceTypes.Where(type => registry.TryGetPlatform(type, out PlatformDescriptor? described) && described.Detection.Any(static signature => signature.Pattern is IOS_PATTERN or XR_PATTERN or NXOS_PATTERN or ASA_PATTERN)).Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(expected, holders);
	}

	private static IDriversBuilder AddByName(IDriversBuilder drivers, string verb) => verb switch
	{
		"AddCiscoIosDriver" => drivers.AddCiscoIosDriver(),
		"AddCiscoXrDriver" => drivers.AddCiscoXrDriver(),
		"AddCiscoNxosDriver" => drivers.AddCiscoNxosDriver(),
		"AddCiscoAsaDriver" => drivers.AddCiscoAsaDriver(),
		_ => throw new ArgumentOutOfRangeException(nameof(verb), verb, "Unknown add verb."),
	};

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

	private async Task<DeviceTypeDetectionResult> DetectAsync(DeviceDriverRegistry registry, string reply)
	{
		ScriptedDeviceTransport transport = TestSessions.NewTransport(_time, HOST_PROMPT);
		_ = transport.Emit(HOST_PROMPT);
		transport.Responder = write =>
		{
			string command = write.TrimEnd('\r', '\n');
			string output = command == FINGERPRINT_COMMAND ? reply : string.Empty;
			return [new ScriptChunk(command + "\r\n" + (output.Length == 0 ? string.Empty : output + "\r\n") + HOST_PROMPT)];
		};

		await using DeviceSession session = await TestSessions.OpenAsync("generic", transport, _time);
		SignatureDeviceTypeDetector detector = new(registry, _time);
		return await detector.DetectAsync(session, null, new DeviceTypeDetectionOptions(), TestSessions.Token);
	}
}
