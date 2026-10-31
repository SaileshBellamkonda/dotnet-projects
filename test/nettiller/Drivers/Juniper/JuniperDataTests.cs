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
public sealed class JuniperDataTests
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
	/// Verifies, for each line of the table, that the normalizer of a host that added the driver drops it or keeps it as the row says, with one ordinary line on either side that is never touched: the two rules apply to the platform and to its alias and to no
	/// other family.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	/// <param name="line">The line.</param>
	/// <param name="dropped">Whether the line is dropped.</param>
	[Theory]
	[MemberData(nameof(ShapeRows))]
	public void Normalize_OnAHostWithTheDriver_DropsOrKeepsTheHeaderComments(string deviceType, string line, bool dropped)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(line);
		string input = $"hostname r1\n{line}\nend";

		// Act
		string normalized = NormalizerOf(static drivers => drivers.AddJuniperDriver()).Normalize(input, deviceType);

		// Assert
		Assert.Equal(dropped ? "hostname r1\nend" : $"hostname r1\n{line.TrimEnd()}\nend", normalized);
	}

	/// <summary>
	/// Verifies, for each line that a host with the driver drops, that a host that did not add the driver keeps it: the rule comes with the verb of the package and with nothing else.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	/// <param name="line">The line.</param>
	[Theory]
	[MemberData(nameof(DroppedRows))]
	public void Normalize_OnAHostWithoutTheDriver_KeepsEveryHeaderComment(string deviceType, string line)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(line);
		string input = $"hostname r1\n{line}\nend";

		// Act
		string normalized = NormalizerOf(null).Normalize(input, deviceType);

		// Assert
		Assert.Equal($"hostname r1\n{line.TrimEnd()}\nend", normalized);
	}

	/// <summary>
	/// Verifies, for each line that a host with the driver drops, that the normalizer made with the public constructor keeps it: that normalizer knows the built-in platforms of the core only, so it applies none of the data of a driver package.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	/// <param name="line">The line.</param>
	[Theory]
	[MemberData(nameof(DroppedRows))]
	public void Normalize_WithThePublicConstructor_KeepsEveryHeaderComment(string deviceType, string line)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(line);
		string input = $"hostname r1\n{line}\nend";

		// Act
		string normalized = new ConfigNormalizer().Normalize(input, deviceType);

		// Assert
		Assert.Equal($"hostname r1\n{line.TrimEnd()}\nend", normalized);
	}

	/// <summary>
	/// Verifies that a configuration text that holds both header comments is normalized to the text without them for each of the two device types of the platform on a host with the driver, and to the text with them on a host without it, with the lines around them
	/// untouched.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	[Theory]
	[InlineData("juniper_junos")]
	[InlineData("juniper")]
	public void Normalize_OfAConfigWithBothHeaders_DependsOnTheDriverOnly(string deviceType)
	{
		// Act
		string with = NormalizerOf(static drivers => drivers.AddJuniperDriver()).Normalize(BOTH_HEADERS, deviceType);
		string without = NormalizerOf(null).Normalize(BOTH_HEADERS, deviceType);

		// Assert
		Assert.Equal("version 21.4R3;\nsystem {\n    host-name junos1;\n}", with);
		Assert.Equal(BOTH_HEADERS, without);
	}

	/// <summary>
	/// Verifies that an unknown device type, which applies every family, drops the header comments on a host with the driver, and that a missing device type does too.
	/// </summary>
	[Fact]
	public void Normalize_ForAnUnknownOrMissingDeviceType_OnAHostWithTheDriver_AppliesTheRulesOfEveryFamily()
	{
		// Arrange
		ConfigNormalizer normalizer = NormalizerOf(static drivers => drivers.AddJuniperDriver());

		// Act
		string unknown = normalizer.Normalize(BOTH_HEADERS, "unknown_device");
		string missing = normalizer.Normalize(BOTH_HEADERS, null);

		// Assert
		Assert.Equal("version 21.4R3;\nsystem {\n    host-name junos1;\n}", unknown);
		Assert.Equal("version 21.4R3;\nsystem {\n    host-name junos1;\n}", missing);
	}

	/// <summary>
	/// Verifies that the family rules carry the family <c>junos</c>, the pattern with the inline option for letter case, and the evidence that says why the line is volatile: the two rules of the package, each with its own pattern and its own text.
	/// </summary>
	[Fact]
	public void Rules_OfJunos_HaveTheFamilyThePatternAndTheEvidence()
	{
		// Act
		FamilyVolatileLineRule commit = JunosConfigData.LastCommitRule;
		FamilyVolatileLineRule changed = JunosConfigData.LastChangedRule;

		// Assert
		Assert.Equal("junos", commit.Family.Name);
		Assert.Equal(@"(?i)^\s*##\s*Last commit:.*$", commit.Pattern);
		Assert.Equal("Junos prints a comment with the time and user of the last commit; it changes on every commit.", commit.Evidence);
		Assert.Equal("junos", changed.Family.Name);
		Assert.Equal(@"(?i)^\s*##\s*Last changed:.*$", changed.Pattern);
		Assert.Equal("Junos prints a comment with the time of the last change; it changes on every edit.", changed.Evidence);
		Assert.Equal("junos", JunosConfigData.Family.Name);
	}

	/// <summary>
	/// Verifies that the remove verb takes the rules out with the driver: the normalizer of a host that added the driver and removed it again hands out the text of a host that never added it, for the device types of the removed platform (which no platform describes
	/// any more), for a device type that no platform describes, and for two device types of platforms of other families (one of a family of its own, one of no family), and both header comments are kept.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	[Theory]
	[InlineData("juniper_junos")]
	[InlineData("juniper")]
	[InlineData("unknown_device")]
	[InlineData(ProbeDevices.OTHER_FAMILY)]
	[InlineData(ProbeDevices.NO_FAMILY)]
	public void Normalize_AfterTheDriverWasRemoved_GivesTheTextOfAHostThatNeverAddedIt(string deviceType)
	{
		// Arrange
		ConfigNormalizer never = NormalizerOf(null);
		ConfigNormalizer removed = NormalizerOf(static drivers => drivers.AddJuniperDriver().RemoveJuniperDriver());

		// Act
		string afterTheRemoval = removed.Normalize(BOTH_HEADERS, deviceType);

		// Assert
		Assert.Equal(never.Normalize(BOTH_HEADERS, deviceType), afterTheRemoval);
		Assert.Contains(COMMIT_HEADER, afterTheRemoval, StringComparison.Ordinal);
		Assert.Contains(CHANGED_HEADER, afterTheRemoval, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the rules are put back when the driver is added again after it was removed: the add verb puts the rules in force on every call, so the header comments are dropped again.
	/// </summary>
	[Fact]
	public void Normalize_AfterTheDriverWasRemovedAndAddedAgain_DropsTheHeaderCommentsAgain()
	{
		// Arrange
		ConfigNormalizer again = NormalizerOf(static drivers => drivers.AddJuniperDriver().RemoveJuniperDriver().AddJuniperDriver());

		// Act
		string normalized = again.Normalize(BOTH_HEADERS, DEVICE_TYPE);

		// Assert
		Assert.Equal("version 21.4R3;\nsystem {\n    host-name junos1;\n}", normalized);
	}

	/// <summary>
	/// Verifies that the remove verb takes out the two rules of the package and nothing else: a rule of the host for the same family, with another pattern, and the built-in patterns stay in force, while the header comments of the package come back. The removed
	/// platform resolves to every family, so the rule of the host and the built-in uptime pattern reach its device type.
	/// </summary>
	[Fact]
	public void Normalize_AfterTheDriverWasRemoved_KeepsTheRuleOfTheHostAndTheBuiltInPatterns()
	{
		// Arrange
		FamilyVolatileLineRule hostRule = new(ConfigFamilyId.FromName("junos"), @"^# custom \d+$", "A line of the host.");
		const string INPUT = "hostname r1\n# custom 5\n# uptime 12 days\n" + COMMIT_HEADER + "\nend";
		ConfigNormalizer normalizer = NormalizerOfHost(builder => builder
			.ConfigureDrivers(static drivers => drivers.AddJuniperDriver())
			.ConfigureConfigRules(rules => rules.AddFamilyVolatileLineRule(hostRule))
			.ConfigureDrivers(static drivers => drivers.RemoveJuniperDriver()));

		// Act
		string forTheRemovedPlatform = normalizer.Normalize(INPUT, DEVICE_TYPE);
		string forAnotherFamily = normalizer.Normalize(INPUT, ProbeDevices.OTHER_FAMILY);

		// Assert
		Assert.Equal("hostname r1\n" + COMMIT_HEADER + "\nend", forTheRemovedPlatform);
		Assert.Equal("hostname r1\n# custom 5\n" + COMMIT_HEADER + "\nend", forAnotherFamily);
	}

	/// <summary>
	/// Verifies that the rules of the package are not built-in rules: a host that added the driver and then took the built-in volatile-line rules out still drops the header comments of a Junos configuration, while the built-in rules are gone (the line that the
	/// built-in uptime pattern drops is kept, for a device type of another family as for the platform).
	/// </summary>
	[Fact]
	public void Normalize_AfterTheBuiltInRulesWereRemoved_StillDropsTheHeaderCommentsOfAJunosConfig()
	{
		// Arrange
		ConfigNormalizer normalizer = NormalizerOfHost(static builder => builder
			.ConfigureDrivers(static drivers => drivers.AddJuniperDriver())
			.ConfigureConfigRules(static rules => rules.RemoveBuiltInVolatileLineRules()));

		// Act
		string forJunos = normalizer.Normalize(BOTH_HEADERS_WITH_AN_UPTIME_LINE, DEVICE_TYPE);
		string forAnotherFamily = normalizer.Normalize(BOTH_HEADERS_WITH_AN_UPTIME_LINE, ProbeDevices.OTHER_FAMILY);

		// Assert
		Assert.Equal("version 21.4R3;\n# uptime 12 days\nsystem {\n}", forJunos);
		Assert.Equal(BOTH_HEADERS_WITH_AN_UPTIME_LINE, forAnotherFamily);
	}

	/// <summary>
	/// Documents a limitation of the removal: the remove verb of the drivers scope takes out the driver and not the two rules of the package, so for the device type of the removed platform, which now resolves to every family, the header comments are still dropped as
	/// before the call, and both family rules are still in force in the feature log. A host that wants the rules withdrawn with the driver calls <see cref="JuniperDriverExtensions.RemoveJuniperDriver"/>, which the other tests of this class cover.
	/// </summary>
	[Fact]
	public void Normalize_AfterTheCoreRemoveOfTheDriver_StillDropsTheHeaderComments_DocumentedLimitationUseRemoveJuniperDriver()
	{
		// Arrange
		ConfigNormalizer present = NormalizerOf(static drivers => drivers.AddJuniperDriver());
		ConfigNormalizer coreRemoved = NormalizerOf(static drivers => drivers.AddJuniperDriver().Remove(HOST_OWNER, DEVICE_TYPE));
		CatalogView catalog = CatalogOf(static drivers => drivers.AddJuniperDriver().Remove(HOST_OWNER, DEVICE_TYPE));

		// Act
		string afterTheCoreRemove = coreRemoved.Normalize(BOTH_HEADERS, DEVICE_TYPE);

		// Assert
		Assert.Equal(present.Normalize(BOTH_HEADERS, DEVICE_TYPE), afterTheCoreRemove);
		Assert.Equal("version 21.4R3;\nsystem {\n    host-name junos1;\n}", afterTheCoreRemove);
		Assert.Equal(2, catalog.Effective.Count(IsFamilyRule));
	}

	/// <summary>
	/// Documents the same limitation for the group verb of the drivers scope: <c>RemoveGroup</c> takes the driver out by the name of its group and not the two rules of the package, so for the device type of the removed platform, which now
	/// resolves to every family, the header comments are dropped as they were before the call, and both family rules are still in force in the feature log. <see cref="JuniperDriverExtensions.RemoveJuniperDriver"/> withdraws them.
	/// </summary>
	[Fact]
	public void Normalize_AfterTheCoreRemoveGroupOfTheDriver_StillDropsTheHeaderComments_DocumentedLimitationUseRemoveJuniperDriver()
	{
		// Arrange
		ConfigNormalizer present = NormalizerOf(static drivers => drivers.AddJuniperDriver());
		ConfigNormalizer groupRemoved = NormalizerOf(static drivers => drivers.AddJuniperDriver().RemoveGroup(HOST_OWNER, "Juniper"));
		CatalogView catalog = CatalogOf(static drivers => drivers.AddJuniperDriver().RemoveGroup(HOST_OWNER, "Juniper"));

		// Act
		string afterTheCoreRemoveGroup = groupRemoved.Normalize(BOTH_HEADERS, DEVICE_TYPE);

		// Assert
		Assert.Equal(present.Normalize(BOTH_HEADERS, DEVICE_TYPE), afterTheCoreRemoveGroup);
		Assert.Equal("version 21.4R3;\nsystem {\n    host-name junos1;\n}", afterTheCoreRemoveGroup);
		Assert.Equal(2, catalog.Effective.Count(IsFamilyRule));
		Assert.Null(RegistryOf(static drivers => drivers.AddJuniperDriver().RemoveGroup(HOST_OWNER, "Juniper")).GetPortStateProfile(DEVICE_TYPE));
	}

	/// <summary>
	/// Verifies that the port-state profile of the platform comes with the driver: a host that added the driver reads it from the registry under both device types, with the status command, the seven diagnostic commands, the two lines that change the state, the state
	/// patterns, the patterns for an interface that does not exist and the pattern of the name, and the commit flags of a shared candidate, and a host that did not add the driver, or removed it again, has none.
	/// </summary>
	[Fact]
	public void PortStateProfile_OfTheDriver_IsInTheRegistryOfAHostThatAddedItAndOnlyThere()
	{
		// Act
		ResolvedPortStateProfile? added = RegistryOf(static drivers => drivers.AddJuniperDriver()).GetPortStateProfile(DEVICE_TYPE);
		ResolvedPortStateProfile? viaAlias = RegistryOf(static drivers => drivers.AddJuniperDriver()).GetPortStateProfile("juniper");
		ResolvedPortStateProfile? never = RegistryOf(null).GetPortStateProfile(DEVICE_TYPE);
		ResolvedPortStateProfile? removed = RegistryOf(static drivers => drivers.AddJuniperDriver().RemoveJuniperDriver()).GetPortStateProfile(DEVICE_TYPE);

		// Assert
		Assert.NotNull(added);
		Assert.Equal("show interfaces {interface}", added.Profile.StatusCommand);
		Assert.Equal(
			[
				"show interfaces {interface}",
				"show interfaces descriptions {interface}",
				"show interfaces diagnostics optics {interface}",
				"show poe interface {interface}",
				"show lldp neighbors interface {interface}",
				"show interfaces {interface} extensive",
				"show log messages | match {interface} | last 50",
			],
			added.Profile.DiagnosticCommands);
		Assert.Equal(["set interfaces {interface} disable"], added.Profile.ShutdownCommands);
		Assert.Equal(["delete interfaces {interface} disable"], added.Profile.NoShutdownCommands);
		Assert.Equal([@"^Physical interface: \S+, (?:Disabled|Administratively down)\b"], added.Profile.AdminDownPatterns);
		Assert.Equal(["Physical link is Up"], added.Profile.OperUpPatterns);
		Assert.Equal(["Physical link is Down"], added.Profile.OperDownPatterns);
		Assert.Equal(["error: device .* not found", "is not a valid interface name"], added.Profile.NotFoundPatterns);
		Assert.Equal(@"^Physical interface: (?<name>[^,\s]+),", added.Profile.NamePattern);
		Assert.True(added.CommitAfter);
		Assert.True(added.SharedCandidate);
		Assert.NotNull(viaAlias);
		Assert.Equal(added.Profile, viaAlias.Profile);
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
		DeviceDriverRegistry registry = RegistryOf(static drivers => drivers.AddJuniperDriver());

		// Act
		bool described = registry.TryGetPlatform(DEVICE_TYPE, out PlatformDescriptor? platform);

		// Assert
		Assert.True(described);
		Assert.True(platform!.Extensions.ContainsKey("port-state"));
		Assert.True(platform.TryGetExtension("port-state", out PortStateProfile? profile));
		Assert.Equal("show interfaces {interface}", profile.StatusCommand);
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
		_ = added.AddNetTiller().ConfigureDrivers(drivers => drivers.AddJuniperDriver().AddPortStateProfile(DEVICE_TYPE, replacement));
		ServiceCollection updated = new();
		_ = updated.AddNetTiller().ConfigureDrivers(drivers => drivers.AddJuniperDriver().UpdatePortStateProfile(DEVICE_TYPE, replacement));
		using ServiceProvider addedProvider = added.BuildServiceProvider();
		using ServiceProvider updatedProvider = updated.BuildServiceProvider();
		FeatureCatalog addedCatalog = addedProvider.GetRequiredService<FeatureCatalog>();
		FeatureCatalog updatedCatalog = updatedProvider.GetRequiredService<FeatureCatalog>();

		// Act
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => addedProvider.GetRequiredService<IOptions<NetTillerOptions>>().Value);
		_ = updatedProvider.GetRequiredService<IOptions<NetTillerOptions>>().Value;

		// Assert
		FeatureFinding problem = new(FeatureSeams.PLATFORM_DATA, "extension.juniper_junos.port-state", null, FeatureSeverity.Problem, HELD_TEXT, "GoldBull.NetTiller.Profiles");
		Assert.Equal([problem], addedCatalog.Findings);
		Assert.Equal([problem], addedCatalog.OpenProblems);
		Assert.Equal(["NetTiller feature problem on the seam 'platform-data' (key 'extension.juniper_junos.port-state'): " + HELD_TEXT], failure.Failures);
		Assert.False(addedProvider.GetRequiredService<DeviceDriverRegistry>().GetPortStateProfile(DEVICE_TYPE)!.Profile.EmptyReplyIsNotFound);
		Assert.Empty(updatedCatalog.Findings);
		Assert.Empty(updatedCatalog.OpenProblems);
		Assert.True(updatedProvider.GetRequiredService<DeviceDriverRegistry>().GetPortStateProfile(DEVICE_TYPE)!.Profile.EmptyReplyIsNotFound);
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
