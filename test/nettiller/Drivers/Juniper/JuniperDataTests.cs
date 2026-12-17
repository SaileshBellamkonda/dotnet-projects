// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Juniper;

/// <summary>
/// Tests of the data that travels with the Junos driver: the detection fingerprint, the description of the platform, the port-state profile, the config family <c>junos</c> with the two rules that drop the header comments a commit and a change rewrite, and
/// the fact that each of them is in force exactly when the verb that adds the driver was called and is gone, or never was there, when it was not.
/// </summary>
/// <remarks>
/// <para>
/// Every expectation is a fixed literal. The fingerprint, the description and the two rules are what the platform was written from, so a change to one of them is a change to what the platform recognizes, sends and hashes, and must be made on purpose. Every row of the
/// shape table is a device type, a line and whether the normalizer of a host that added the driver drops the line; all matching is case-insensitive over one whole line, and a line that is kept loses its trailing white space. The dates are synthetic. The same table
/// is run against a host that did not add the driver, which keeps every line, and against the normalizer that is made with its public constructor, which knows no vendor data. The device that the detection tests play is scripted in the test: it prints the reply of
/// <c>show version</c> that the row of the theory asks for.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class JuniperDataTests
{
	private const string DEVICE_TYPE = "juniper_junos";

	private const string COMMIT_HEADER = "## Last commit: 2030-01-01 00:00:00 UTC by backupsvc";

	private const string CHANGED_HEADER = "## Last changed: 2030-01-01 00:00:00 UTC";

	private const string BOTH_HEADERS = "version 21.4R3;\n" + COMMIT_HEADER + "\n" + CHANGED_HEADER + "\nsystem {\n    host-name junos1;\n}";

	private const string BOTH_HEADERS_WITH_AN_UPTIME_LINE = "version 21.4R3;\n" + COMMIT_HEADER + "\n" + CHANGED_HEADER + "\n# uptime 12 days\nsystem {\n}";

	private const string HOST_OWNER = "Acme.Host";

	// The prompt of a device in the operational mode as a generic session sees it, with the line end before it.
	private const string HOST_PROMPT = "\r\nhost# ";

	// The fixed text of the problem that a profile added for a platform whose description holds one gets.
	private const string HELD_TEXT = "The description of the platform holds an entry under this key, so this call changed nothing. Update the extension to replace the entry.";

	private static readonly (string DeviceType, string Line, bool Dropped)[] _rows =
	[
		// junos.last-commit: the comment with the time and user of the last commit: two number signs, optional white space, the words Last commit and a colon, then anything.
		("juniper_junos", "## Last commit: 2030-01-01 00:00:00 UTC by backupsvc", true),
		("juniper", "## Last commit: 2030-01-01 00:00:00 UTC by backupsvc", true),
		("JUNIPER_JUNOS", "## Last commit: 2030-01-01 00:00:00 UTC by backupsvc", true),
		("juniper_junos", "## last commit: 2030-01-01 00:00:00 UTC by backupsvc", true),
		("juniper_junos", "## LAST COMMIT: 2030-01-01 00:00:00 UTC by backupsvc", true),
		("juniper_junos", "##Last commit: 2030-01-01 00:00:00 UTC", true),
		("juniper_junos", "##   Last commit: 2030-01-01 00:00:00 UTC", true),
		("juniper_junos", "  ## Last commit: 2030-01-01 00:00:00 UTC by backupsvc", true),
		("juniper_junos", "## Last commit:", true),
		("juniper_junos", "## Last commit: 2030-01-01 00:00:00 UTC by backupsvc   ", true),
		("juniper_junos", "# Last commit: 2030-01-01 00:00:00 UTC", false),
		("juniper_junos", "### Last commit: 2030-01-01 00:00:00 UTC", false),
		("juniper_junos", "## Last commit 2030-01-01 00:00:00 UTC", false),
		("juniper_junos", "## Last committed: 2030-01-01 00:00:00 UTC", false),
		("juniper_junos", "set system host-name ## Last commit: x", false),
		("juniper_junos", "## SECRET-DATA", false),
		(ProbeDevices.OTHER_FAMILY, "## Last commit: 2030-01-01 00:00:00 UTC", false),
		(ProbeDevices.OTHER_FAMILY, "## Last commit: 2030-01-01 00:00:00 UTC by backupsvc", false),
		(ProbeDevices.NO_FAMILY, "## Last commit: 2030-01-01 00:00:00 UTC", false),

		// junos.last-changed: the comment with the time of the last change: the same shape with the words Last changed.
		("juniper_junos", "## Last changed: 2030-01-01 00:00:00 UTC", true),
		("juniper", "## last changed: 2030-01-01 00:00:00 UTC", true),
		("JUNIPER", "## LAST CHANGED: 2030-01-01 00:00:00 UTC", true),
		("juniper_junos", "##Last changed:2030-01-01", true),
		("juniper_junos", "  ##  Last changed: 2030-01-01 00:00:00 UTC  ", true),
		("juniper_junos", "## Last changed:", true),
		("juniper_junos", "## Last changed 2030-01-01 00:00:00 UTC", false),
		("juniper_junos", "# Last changed: 2030-01-01 00:00:00 UTC", false),
		("juniper_junos", "### Last changed: 2030-01-01 00:00:00 UTC", false),
		("juniper_junos", "## Last change: 2030-01-01 00:00:00 UTC", false),
		("juniper_junos", "## Last modified by tool", false),
		("juniper", "## Last modified by tool", false),
		("juniper_junos", "x ## Last changed: 2030-01-01", false),
		(ProbeDevices.OTHER_FAMILY, "## Last changed: 2030-01-01 00:00:00 UTC", false),
		(ProbeDevices.OTHER_FAMILY, "## last changed: 2030-01-01 00:00:00 UTC", false),
		(ProbeDevices.NO_FAMILY, "## Last changed: 2030-01-01 00:00:00 UTC", false),
	];

	private static readonly (string Reply, bool Identified)[] _replies =
	[
		("Junos: 21.4R3-S3.4", true),
		("JUNOS Software Release [21.4R3-S3.4]", true),
		("JUNOS 21.4R3-S3.4 Software", true),
		("JUNOS Base OS Software Suite [20220718.0aa0a47_builder_stable_11]", true),
		("JUNOS Routing Software Suite [21.4R3-S3.4]", true),
		("JUNOS runtime software suite [21.4R3-S3.4]", true),
		("JUNOS OS Kernel 64-bit XEN [20220718.0aa0a47_builder_stable_11]", true),
		("JUNOS Base Version [21.4R3-S3.4]", false),
		("junos os kernel 64-bit xen [20220718]", true),
		("Hostname: vsrx\r\nModel: vsrx\r\nJunos: 21.4R3-S3.4", true),
		("  Junos: 21.4R3-S3.4", false),
		("Model: vsrx Junos: 21.4R3-S3.4", false),
		("xJunos: 21.4R3-S3.4", false),
		("JUNOS Base OS boot [20220718.0aa0a47_builder_stable_11]", false),
		("JUNOS Software", false),
		("JUNOS", false),
		("Junos Evolved: 22.1R1", false),
		("Junos OS Evolved", false),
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

	/// <summary>Gets the replies to <c>show version</c>: the reply and whether it identifies Junos.</summary>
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
	/// Verifies the fingerprint of the platform with fixed literals: one signature, the reply to <c>show version</c> read as a command reply, matched per line without regard to letter case, with the line that starts with <c>Junos:</c>, the package lines of the software
	/// and the line on which <c>JUNOS</c> is followed later by <c>Software</c> as alternatives, at the priority of a fingerprint that only the platform prints.
	/// </summary>
	[Fact]
	public void Detection_OfThePlatform_HoldsTheVersionReplySignature()
	{
		// Arrange
		DeviceDriverRegistry registry = RegistryOf(static drivers => drivers.AddJuniperDriver());

		// Act
		bool described = registry.TryGetPlatform(DEVICE_TYPE, out PlatformDescriptor? platform);

		// Assert
		Assert.True(described);
		DetectionSignature version = Assert.Single(platform!.Detection);
		Assert.Equal(DetectionSource.Command, version.Source);
		Assert.Equal("show version", version.Command);
		Assert.Equal(@"^Junos:|JUNOS (?:OS Kernel|Software Release)|(?<![^\r\n])(?>[^\r\n]*?\bJUNOS )[^\r\n]* Software\b", version.Pattern);
		Assert.Equal(RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Multiline, version.Options);
		Assert.Equal(90, version.Priority);
	}

	/// <summary>
	/// Verifies that the description of the platform names it <c>juniper_junos</c>, gives it the alias <c>juniper</c> and no other, names the template platform and the config family of the platform (<c>junos</c>, so the family is the one of this platform and not
	/// every family), and accepts the two logins that a Junos device offers: the login of the transport and the dialog in the session, whose first prompt is any prompt that ends in a shell or CLI terminator.
	/// </summary>
	[Fact]
	public void Descriptor_OfThePlatform_HasTheNameTheAliasTheTemplatePlatformTheFamilyAndTheLogins()
	{
		// Arrange
		DeviceDriverRegistry registry = RegistryOf(static drivers => drivers.AddJuniperDriver());

		// Act
		bool described = registry.TryGetPlatform(DEVICE_TYPE, out PlatformDescriptor? platform);
		bool aliasDescribed = registry.TryGetPlatform("juniper", out PlatformDescriptor? viaAlias);

		// Assert
		Assert.True(described);
		Assert.True(aliasDescribed);
		Assert.Same(platform, viaAlias);
		Assert.Equal("juniper_junos", platform!.Name);
		Assert.Equal(["juniper"], platform.Aliases);
		Assert.Equal("juniper_junos", platform.TemplatePlatform);
		Assert.Equal("junos", platform.ConfigFamily.Name);
		Assert.NotEqual(ConfigFamilyId.All, platform.ConfigFamily);
		Assert.Equal([TransportLoginStyle.TransportAuthenticated, TransportLoginStyle.InBandDialog], platform.AcceptedLogins);
		Assert.Equal(@"[%#$>][ \t]*\z", platform.DialogLogin!.PromptPattern);
	}

	/// <summary>
	/// Verifies the session setup of the platform with fixed literals: paging off first, then completion on the space key off, then the screen width of 511 columns, with the roles of the first and the last, and the command that reads the running configuration.
	/// </summary>
	[Fact]
	public void Descriptor_OfThePlatform_HasTheSetupCommandsInOrderAndTheRunningCommand()
	{
		// Arrange
		DeviceDriverRegistry registry = RegistryOf(static drivers => drivers.AddJuniperDriver());

		// Act
		bool described = registry.TryGetPlatform(DEVICE_TYPE, out PlatformDescriptor? platform);

		// Assert
		Assert.True(described);
		string[] commands = [.. platform!.Setup.Select(static step => step.Command)];
		SetupStepRole[] roles = [.. platform.Setup.Select(static step => step.Role)];
		Assert.Equal(["set cli screen-length 0", "set cli complete-on-space off", "set cli screen-width 511"], commands);
		Assert.Equal([SetupStepRole.Paging, SetupStepRole.Other, SetupStepRole.Width], roles);
		Assert.Equal("show configuration", platform.Retrieval.RunningCommand);
	}

	/// <summary>
	/// Verifies the configuration mode of the platform with fixed literals: entered with <c>configure</c> and the words <c>Entering configuration mode</c> as the proof, left with <c>exit configuration-mode</c>, and the question that leaving with pending lines asks,
	/// recognised by its first words and answered <c>yes</c>.
	/// </summary>
	[Fact]
	public void Descriptor_OfThePlatform_HasTheConfigurationModeCommands()
	{
		// Arrange
		DeviceDriverRegistry registry = RegistryOf(static drivers => drivers.AddJuniperDriver());

		// Act
		bool described = registry.TryGetPlatform(DEVICE_TYPE, out PlatformDescriptor? platform);

		// Assert
		Assert.True(described);
		Assert.NotNull(platform!.Config);
		Assert.Equal("configure", platform.Config.EnterCommand);
		Assert.Equal("Entering configuration mode", platform.Config.EnterExpect);
		Assert.Equal("exit configuration-mode", platform.Config.ExitCommand);
		Assert.Equal("Exit with uncommitted changes", platform.Config.ExitRefusalPattern);
		Assert.Equal("yes", platform.Config.ExitRefusalCommand);
	}

	/// <summary>
	/// Verifies the commit model of the platform with fixed literals: a candidate that every administrator shares, discarded with <c>rollback 0</c>, compared with <c>show | compare</c>, committed with <c>commit</c> and its forms with a comment, a trial in minutes and
	/// a check, the characters a comment must not hold, and, for each form, the text of the reply that counts as success.
	/// </summary>
	[Fact]
	public void Descriptor_OfThePlatform_HasTheSharedCandidateCommitModel()
	{
		// Arrange
		DeviceDriverRegistry registry = RegistryOf(static drivers => drivers.AddJuniperDriver());

		// Act
		bool described = registry.TryGetPlatform(DEVICE_TYPE, out PlatformDescriptor? platform);

		// Assert
		Assert.True(described);
		CommitSpec commit = platform!.Commit;
		Assert.Equal(CommitModel.Candidate, commit.Model);
		Assert.Equal(CandidateLifetime.Shared, commit.Lifetime);
		Assert.Equal("rollback 0", commit.DiscardCommand);
		Assert.Equal("show | compare", commit.CandidateDiffCommand);
		Assert.Equal("commit", commit.Command);
		Assert.Equal(CommitFeatures.Comment | CommitFeatures.Confirmed | CommitFeatures.Check, commit.Features);
		Assert.Equal("commit comment \"{comment}\"", commit.CommentTemplate);
		Assert.Equal("\"\\", commit.CommentRejectedCharacters);
		Assert.Equal("commit confirmed {delay}", commit.ConfirmedTemplate);
		Assert.Equal(ConfirmUnit.Minutes, commit.ConfirmUnit);
		Assert.Equal("commit check", commit.CheckCommand);
		Assert.Equal(["commit complete"], commit.SuccessPatterns);
		Assert.Equal([@"commit confirmed will be automatically rolled back in \d+ minutes"], commit.ConfirmedSuccessPatterns);
		Assert.Equal(["configuration check succeeds"], commit.CheckSuccessPatterns);
	}

	/// <summary>
	/// Verifies the default error pattern of the platform with fixed literals: one pattern, matched per line, that finds a syntax error, an unknown command and a line that starts with <c>error:</c>, which comes from the scripted transcript of the platform and not from
	/// a capture of a device.
	/// </summary>
	[Fact]
	public void Descriptor_OfThePlatform_HasTheErrorPatternOfTheTranscript()
	{
		// Arrange
		DeviceDriverRegistry registry = RegistryOf(static drivers => drivers.AddJuniperDriver());

		// Act
		bool described = registry.TryGetPlatform(DEVICE_TYPE, out PlatformDescriptor? platform);

		// Assert
		Assert.True(described);
		ErrorPattern error = Assert.Single(platform!.ErrorPatterns);
		Assert.Equal(@"^[ \t]*(?:syntax error|unknown command\.|error:)", error.Pattern);
		Assert.Equal(RegexOptions.Multiline, error.Options);
		Assert.Equal(PatternOrigin.Transcript, error.Origin);
		Assert.Equal("juniper_junos scripted transcript: a syntax error, an unknown command, and the error line of a failed commit check-out", error.Source);
	}

	/// <summary>
	/// Verifies the detection end to end for each reply to <c>show version</c> of the table: the registry of a host that added the driver reports Junos at the accuracy of a fingerprint that only the platform prints for the replies that identify it and no candidate
	/// for the look-alikes, and the registry of a host that did not add it reports no candidate for any of them, because the detector reads the fingerprints from the descriptions of the registry only.
	/// </summary>
	/// <param name="reply">The reply of the device to <c>show version</c>.</param>
	/// <param name="identified">Whether the reply identifies Junos.</param>
	/// <returns>A task that completes when the checks are done.</returns>
	[Theory]
	[MemberData(nameof(ReplyRows))]
	public async Task Detect_AReplyToShowVersion_IsReportedAsJunosOnlyByAHostThatAddedTheDriver(string reply, bool identified)
	{
		// Arrange
		DeviceDriverRegistry with = RegistryOf(static drivers => drivers.AddJuniperDriver());
		DeviceDriverRegistry without = RegistryOf(null);

		// Act
		DeviceTypeDetectionResult found = await DetectAsync(with, reply);
		DeviceTypeDetectionResult missed = await DetectAsync(without, reply);

		// Assert
		Assert.Equal(identified ? [new DeviceTypeMatch("juniper_junos", 90)] : [], found.Candidates);
		Assert.Equal(identified, found.BestMatch == "juniper_junos");
		Assert.Empty(missed.Candidates);
		Assert.NotEqual("juniper_junos", missed.BestMatch);
	}

	private static bool IsFamilyRule(FeatureRecord record) =>
		record.Seam == FeatureSeams.CONFIG_RULE && record.Key.StartsWith("family-volatile-line.", StringComparison.Ordinal);

	private static PortStateProfile ProfileOfTheDriver()
	{
		DeviceDriverRegistry registry = RegistryOf(static drivers => drivers.AddJuniperDriver());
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
