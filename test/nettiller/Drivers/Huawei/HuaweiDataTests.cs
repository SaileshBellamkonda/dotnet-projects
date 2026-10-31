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
public sealed class HuaweiDataTests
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

	/// <summary>
	/// Verifies the fingerprint of the platform of VRP with fixed literals: one signature, the reply to <c>display version</c> read as a command reply, matched without regard to letter case, with the long form of the banner and the short form with the registered-mark
	/// sign spelled <c>(R)</c> as alternatives, at the priority of a fingerprint that the more specific platform shares; the alias resolves to the same platform.
	/// </summary>
	[Fact]
	public void Detection_OfVrp_HoldsTheDisplayVersionSignatureAtTheSharedPriority()
	{
		// Arrange
		DeviceDriverRegistry registry = RegistryOf(static drivers => drivers.AddHuaweiDrivers());

		// Act
		bool described = registry.TryGetPlatform(VRP, out PlatformDescriptor? platform);
		bool aliasDescribed = registry.TryGetPlatform(ALIAS, out PlatformDescriptor? viaAlias);

		// Assert
		Assert.True(described);
		DetectionSignature banner = Assert.Single(platform!.Detection);
		Assert.Equal(DetectionSource.Command, banner.Source);
		Assert.Equal("display version", banner.Command);
		Assert.Equal(@"Huawei Versatile Routing Platform Software|VRP \(R\) software", banner.Pattern);
		Assert.Equal(RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, banner.Options);
		Assert.Equal(75, banner.Priority);
		Assert.True(aliasDescribed);
		Assert.Same(platform, viaAlias);
	}

	/// <summary>
	/// Verifies the fingerprint of the platform of VRPv8 with fixed literals: one signature, the same command, the short banner with a version whose number is 8 and is not followed by another digit, matched without regard to letter case, at the priority of a fingerprint that
	/// only the platform prints, which is strictly above the priority of the platform it refines.
	/// </summary>
	[Fact]
	public void Detection_OfVrpv8_HoldsTheVersionEightSignatureAtTheSpecificPriority()
	{
		// Arrange
		DeviceDriverRegistry registry = RegistryOf(static drivers => drivers.AddHuaweiDrivers());

		// Act
		bool described = registry.TryGetPlatform(VRPV8, out PlatformDescriptor? platform);

		// Assert
		Assert.True(described);
		DetectionSignature banner = Assert.Single(platform!.Detection);
		Assert.Equal(DetectionSource.Command, banner.Source);
		Assert.Equal("display version", banner.Command);
		Assert.Equal(@"VRP \(R\) software, Version 8(?![0-9])", banner.Pattern);
		Assert.Equal(RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, banner.Options);
		Assert.Equal(90, banner.Priority);
		Assert.Equal(75, DetectionSignature.SHARED_PRIORITY);
		Assert.Equal(90, DetectionSignature.SPECIFIC_PRIORITY);
	}

	/// <summary>
	/// Verifies the detection end to end for each reply to <c>display version</c> of the table: the registry of a host that added both drivers reports the platforms that the reply identifies with their accuracy (the specific platform first for a version 8 banner, which the
	/// platform of VRP shares) and no candidate for the look-alikes, and the registry of a host that did not add the drivers reports no candidate for any of them, because the detector reads the fingerprints from the descriptions of the registry only.
	/// </summary>
	/// <param name="reply">The reply of the device to <c>display version</c>.</param>
	/// <param name="candidates">The candidates as "device type:accuracy", comma separated, in the order reported; empty for none.</param>
	/// <returns>A task that completes when the checks are done.</returns>
	[Theory]
	[MemberData(nameof(ReplyRows))]
	public async Task Detect_AReplyToDisplayVersion_IsReportedOnlyByAHostThatAddedTheDrivers(string reply, string candidates)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(reply);
		ArgumentNullException.ThrowIfNull(candidates);
		DeviceDriverRegistry with = RegistryOf(static drivers => drivers.AddHuaweiDrivers());
		DeviceDriverRegistry without = RegistryOf(null);

		// Act
		DeviceTypeDetectionResult found = await DetectAsync(with, reply);
		DeviceTypeDetectionResult missed = await DetectAsync(without, reply);

		// Assert
		Assert.Equal(candidates, string.Join(',', found.Candidates.Select(static candidate => $"{candidate.DeviceType}:{candidate.Accuracy}")));
		Assert.Equal(candidates.Length == 0 ? null : candidates[..candidates.IndexOf(':', StringComparison.Ordinal)], found.BestMatch);
		Assert.Empty(missed.Candidates);
		Assert.NotEqual("huawei", missed.BestMatch);
		Assert.NotEqual("huawei_vrpv8", missed.BestMatch);
	}

	/// <summary>
	/// Verifies that a host that added the driver of VRP only reports the platform of VRP for a version 8 banner, and a host that added the driver of VRPv8 only reports the platform of VRPv8 for it and nothing for a banner of an earlier version: each fingerprint comes with the
	/// verb of its own driver.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task Detect_AVersionEightBanner_IsReportedByTheDriverThatWasAddedAndNoOtherPlatform()
	{
		// Arrange
		const string VERSION_8 = "VRP (R) software, Version 8.180 (CE6850 V200R019C10SPC800)";
		const string VERSION_5 = "VRP (R) software, Version 5.170 (S5720 V200R011C10SPC600)";

		// Act
		DeviceTypeDetectionResult vrpOnly = await DetectAsync(RegistryOf(static drivers => drivers.AddHuaweiDriver()), VERSION_8);
		DeviceTypeDetectionResult vrpv8Only = await DetectAsync(RegistryOf(static drivers => drivers.AddHuaweiVrpv8Driver()), VERSION_8);
		DeviceTypeDetectionResult vrpv8OnlyOld = await DetectAsync(RegistryOf(static drivers => drivers.AddHuaweiVrpv8Driver()), VERSION_5);

		// Assert
		Assert.Equal([new DeviceTypeMatch("huawei", 75)], vrpOnly.Candidates);
		Assert.Equal([new DeviceTypeMatch("huawei_vrpv8", 90)], vrpv8Only.Candidates);
		Assert.Empty(vrpv8OnlyOld.Candidates);
	}

	/// <summary>
	/// Verifies the description of the platform of VRP with fixed literals: the name <c>huawei</c>, the one alias <c>huawei_vrp</c>, the config family <c>vrp</c> (so the family is the one of this platform and not every family), the two logins that the platform accepts (the
	/// login of the transport and the dialog in the session), and the template platform that its templates are filed under.
	/// </summary>
	[Fact]
	public void Descriptor_OfVrp_HasTheNameTheAliasTheFamilyTheLoginsAndTheTemplatePlatform()
	{
		// Arrange
		PlatformDescriptor platform = PlatformOf(VRP);

		// Assert
		Assert.Equal("huawei", platform.Name);
		Assert.Equal(["huawei_vrp"], platform.Aliases);
		Assert.Equal("vrp", platform.ConfigFamily.Name);
		Assert.NotEqual(ConfigFamilyId.All, platform.ConfigFamily);
		Assert.Equal([TransportLoginStyle.TransportAuthenticated, TransportLoginStyle.InBandDialog], platform.AcceptedLogins);
		Assert.Equal("huawei_vrp", platform.TemplatePlatform);
		Assert.Empty(platform.TemplateFallbackPlatforms);
	}

	/// <summary>
	/// Verifies the description of the platform of VRPv8 with fixed literals: the name <c>huawei_vrpv8</c>, no alias, the config family that stands for every family, the one login that the platform accepts (the login of the transport, with no dialog in the session), and the
	/// template platform of its own with the templates of VRP as the fallback.
	/// </summary>
	[Fact]
	public void Descriptor_OfVrpv8_HasTheNameNoAliasTheFamilyOfEveryFamilyTheLoginAndTheFallbackTemplates()
	{
		// Arrange
		PlatformDescriptor platform = PlatformOf(VRPV8);

		// Assert
		Assert.Equal("huawei_vrpv8", platform.Name);
		Assert.Empty(platform.Aliases);
		Assert.Equal(ConfigFamilyId.All, platform.ConfigFamily);
		Assert.Equal([TransportLoginStyle.TransportAuthenticated], platform.AcceptedLogins);
		Assert.Null(platform.DialogLogin);
		Assert.Equal("huawei_vrpv8", platform.TemplatePlatform);
		Assert.Equal(["huawei_vrp"], platform.TemplateFallbackPlatforms);
	}

	/// <summary>
	/// Verifies the dialog login of the platform of VRP with fixed literals: the patterns of the user-name and password questions, the user name written with the Enter key of the platform (no terminator of its own), the password written with the Enter key too, and no question
	/// that the dialog answers.
	/// </summary>
	[Fact]
	public void Descriptor_OfVrp_HasTheDialogLoginLiterals()
	{
		// Arrange
		DialogLoginSpec dialog = Assert.IsAssignableFrom<DialogLoginSpec>(PlatformOf(VRP).DialogLogin);

		// Assert
		Assert.Equal(@"(?:username|user name|login):[ \t]*\z", dialog.UserNamePattern);
		Assert.Equal(@"password:[ \t]*\z", dialog.PasswordPattern);
		Assert.Null(dialog.UserNameTerminator);
		Assert.Null(dialog.PasswordTerminator);
		Assert.Empty(dialog.Questions);
	}

	/// <summary>
	/// Verifies that both platforms wait five minutes for the end of a save, as a fixed literal.
	/// </summary>
	/// <param name="key">The key of the platform.</param>
	[Theory]
	[InlineData("huawei")]
	[InlineData("huawei_vrpv8")]
	public void Descriptor_OfTheTwoPlatforms_WaitsFiveMinutesForASave(string key) => Assert.Equal(TimeSpan.FromMinutes(5), PlatformOf(key).Timing.SaveTimeout);

	/// <summary>
	/// Verifies that the prompt of VRP is drawn whole on a line of its own and shows the view, so the reply to a mode command ends at the prompt that tells the mode, and that the prompt of VRPv8, which shows the state of the candidate, is the answer to a command and not a
	/// proof of the view: the reply prompt is trusted on VRP and not on VRPv8.
	/// </summary>
	[Fact]
	public void Descriptor_OfTheTwoPlatforms_DifferInTheTrustInTheReplyPromptOnly()
	{
		// Arrange
		PlatformDescriptor vrp = PlatformOf(VRP);
		PlatformDescriptor vrpv8 = PlatformOf(VRPV8);

		// Assert
		Assert.True(vrp.Prompt.TrustsReplyPrompt);
		Assert.False(vrpv8.Prompt.TrustsReplyPrompt);
		Assert.Equal(vrp.Prompt.Pattern, vrpv8.Prompt.Pattern);
		Assert.Equal(vrp.Prompt.Terminators, vrpv8.Prompt.Terminators);
		Assert.Equal(vrp.Prompt.BasePromptLead, vrpv8.Prompt.BasePromptLead);
	}

	/// <summary>
	/// Verifies the rejections of VRP with fixed literals: one pattern, a line that starts after any blanks with <c>Error:</c>, evaluated case-exactly over lines, taken from the transcript of the scripted device, for the lines of a configuration send.
	/// </summary>
	[Fact]
	public void Descriptor_OfVrp_HasTheOneRejectionPatternOfAConfigurationLine()
	{
		// Arrange
		PlatformDescriptor platform = PlatformOf(VRP);

		// Assert
		ErrorPattern rejection = Assert.Single(platform.ErrorPatterns);
		Assert.Equal(@"^[ \t]*Error:", rejection.Pattern);
		Assert.Equal(RegexOptions.Multiline, rejection.Options);
		Assert.Equal(ErrorScope.ConfigLine, rejection.Scope);
		Assert.Equal(PatternOrigin.Transcript, rejection.Origin);
		Assert.Equal("HuaweiScript transcript (RejectedConfig)", rejection.Source);
		Assert.Equal(CommitModel.Immediate, platform.Commit.Model);
		Assert.Null(platform.Commit.Command);
	}

	/// <summary>
	/// Verifies the rejections of VRPv8 with fixed literals: the pattern of VRP and a copy of it for the reply to a commit, with the text of a failed commit taken from its own transcript.
	/// </summary>
	[Fact]
	public void Descriptor_OfVrpv8_HasTheRejectionPatternAndItsCopyForTheCommit()
	{
		// Arrange
		PlatformDescriptor platform = PlatformOf(VRPV8);

		// Assert
		Assert.Equal(3, platform.ErrorPatterns.Count);
		ErrorPattern line = platform.ErrorPatterns[0];
		ErrorPattern commit = platform.ErrorPatterns[1];
		Assert.Equal(@"^[ \t]*Error:", line.Pattern);
		Assert.Equal(RegexOptions.Multiline, line.Options);
		Assert.Equal(ErrorScope.ConfigLine, line.Scope);
		Assert.Equal(PatternOrigin.Transcript, line.Origin);
		Assert.Equal("HuaweiScript transcript (RejectedConfig)", line.Source);
		Assert.Equal(@"^[ \t]*Error:", commit.Pattern);
		Assert.Equal(RegexOptions.Multiline, commit.Options);
		Assert.Equal(ErrorScope.Commit, commit.Scope);
		Assert.Equal(PatternOrigin.Transcript, commit.Origin);
		Assert.Equal("HuaweiScript transcript (FailCommits)", commit.Source);
		ErrorPattern uncommitted = platform.ErrorPatterns[2];
		Assert.Equal("Uncommitted configurations found", uncommitted.Pattern);
		Assert.Equal(ErrorScope.Commit, uncommitted.Scope);
		Assert.Equal(PatternOrigin.Capture, uncommitted.Origin);
	}

	/// <summary>
	/// Verifies that the question <c>return</c> asks on VRPv8 is recognised in both recorded wordings at the end of the text only, and is answered <c>N</c>; VRP knows no such question.
	/// </summary>
	/// <param name="text">The text the device printed.</param>
	/// <param name="isQuestion">Whether the text is the question.</param>
	[Theory]
	[InlineData("Warning: Uncommitted configurations found. Are you sure to commit them before exiting? [Y(yes)/N(no)/C(cancel)]:", true)]
	[InlineData("Warning: Uncommitted configurations found, commit them before exiting? [Y(yes)/N(no)/C(cancel)]:", true)]
	[InlineData("Warning: Uncommitted configurations found, commit them before exiting? [Y(yes)/N(no)/C(cancel)]:C\r\n[*HUAWEI]", false)]
	[InlineData("Warning: Uncommitted configurations found.", false)]
	public void Descriptor_OfVrpv8_AnswersTheExitQuestionWithN(string text, bool isQuestion)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(text);
		ConfigSpec config = Assert.IsAssignableFrom<ConfigSpec>(PlatformOf(VRPV8).Config);

		// Assert
		Assert.Equal(isQuestion, Regex.IsMatch(text, config.ExitRefusalPattern!));
		Assert.Equal("N", config.ExitRefusalCommand);
		Assert.Null(PlatformOf(VRP).Config!.ExitRefusalPattern);
	}

	/// <summary>
	/// Verifies, for each text of the table, which texts the prompt pattern of the platforms takes for a prompt: the user view in angle brackets and every other view in square brackets, with the name of the view after the device name, the marks of two-stage configuration
	/// and the hot-standby prefix, only at the start of a line and with nothing but blanks after the closing character, so a line of output that merely ends in a bracket, a chunk that stops before the closing character and a name with a character outside the set are no prompt.
	/// </summary>
	/// <param name="text">The text.</param>
	/// <param name="isPrompt">Whether the text ends in a prompt.</param>
	[Theory]
	[InlineData("<HUAWEI>", true)]
	[InlineData("[HUAWEI]", true)]
	[InlineData("[~HUAWEI]", true)]
	[InlineData("[*HUAWEI]", true)]
	[InlineData("<~HUAWEI>", true)]
	[InlineData("[HUAWEI-GigabitEthernet0/0/1]", true)]
	[InlineData("[~HUAWEI-Vlanif10]  ", true)]
	[InlineData("HRP_M<HUAWEI>", true)]
	[InlineData("HRP_S[HUAWEI-GigabitEthernet0/0/1]", true)]
	[InlineData("<core-sw_01.lab 2>", true)]
	[InlineData("display version\r\n<HUAWEI>", true)]
	[InlineData("<HUAWEI", false)]
	[InlineData("HUAWEI>", false)]
	[InlineData("<>", false)]
	[InlineData("[]", false)]
	[InlineData("<HUA#WEI>", false)]
	[InlineData("HRP_X<HUAWEI>", false)]
	[InlineData("Total [3]", false)]
	[InlineData("Error: bad [3]", false)]
	[InlineData("<HUAWEI>\r\n", false)]
	[InlineData("<HUAWEI>\n", false)]
	[InlineData("<HUAWEI>\nfoo", false)]
	[InlineData("<HUAWEI> display", false)]
	public void Prompt_PatternOfTheDescription_TakesOnlyAWholePromptAtTheEndOfTheTextForAPrompt(string text, bool isPrompt)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(text);
		PlatformDescriptor platform = PlatformOf(VRP);

		// Act
		bool matched = Regex.IsMatch(text, platform.Prompt.Pattern!, platform.Prompt.PatternOptions);

		// Assert
		Assert.Equal(isPrompt, matched);
	}

	/// <summary>
	/// Verifies, for each text of the table, which prompts the mode rule of the platforms takes for the configuration mode: a prompt in square brackets, whatever the view, with the marks and the hot-standby prefix, and never the user view in angle brackets or a text that
	/// continues after the closing bracket.
	/// </summary>
	/// <param name="text">The text.</param>
	/// <param name="isConfig">Whether the text is a prompt of the configuration mode.</param>
	[Theory]
	[InlineData("[HUAWEI]", true)]
	[InlineData("[~HUAWEI]", true)]
	[InlineData("[*HUAWEI-GigabitEthernet0/0/1]", true)]
	[InlineData("HRP_M[HUAWEI]", true)]
	[InlineData("HRP_S[HUAWEI-aaa] ", true)]
	[InlineData("<HUAWEI>", false)]
	[InlineData("HRP_M<HUAWEI>", false)]
	[InlineData("[HUAWEI] x", false)]
	[InlineData("x [HUAWEI]", false)]
	public void ConfigMode_RuleOfTheDescription_TakesAPromptInSquareBracketsForTheConfigurationMode(string text, bool isConfig)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(text);
		ModeRule mode = Assert.Single(PlatformOf(VRP).Prompt.Modes);

		// Act
		bool matched = Regex.IsMatch(text, mode.Pattern, mode.Options);

		// Assert
		Assert.Equal(isConfig, matched);
	}

	/// <summary>
	/// Verifies, for each text of the table, which replies the rejection pattern of the platforms takes for a rejected line: a line that starts after any blanks with <c>Error:</c> in capitals as written, anywhere in a reply of several lines, and never a notice, a warning or
	/// an <c>Error:</c> that comes after other text, or the word in lower case.
	/// </summary>
	/// <param name="reply">The reply of the device.</param>
	/// <param name="rejected">Whether the reply holds a rejection.</param>
	[Theory]
	[InlineData("Error: Unrecognized command found at '^' position.", true)]
	[InlineData("  Error: Wrong parameter found at '^' position.", true)]
	[InlineData("\tError:", true)]
	[InlineData("Info: done\r\nError: Too many parameters found at '^' position.", true)]
	[InlineData("Info: Error: the first line is a notice", false)]
	[InlineData("Warning: Error: x", false)]
	[InlineData("error: lower case", false)]
	[InlineData("ERROR: capitals", false)]
	[InlineData("An Error: in the middle", false)]
	[InlineData("Info: Done.", false)]
	public void Rejection_PatternOfTheDescription_TakesALineThatStartsWithErrorForARejection(string reply, bool rejected)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(reply);
		ErrorPattern pattern = PlatformOf(VRP).ErrorPatterns[0];

		// Act
		bool matched = Regex.IsMatch(reply, pattern.Pattern, pattern.Options);

		// Assert
		Assert.Equal(rejected, matched);
	}

	/// <summary>
	/// Verifies that the escape sequences are removed and nothing is taken out before them.
	/// </summary>
	[Fact]
	public void Terminal_OfTheDescription_RemovesEscapeSequencesAndNothingElse()
	{
		// Arrange
		TerminalSpec terminal = PlatformOf(VRP).Terminal;

		// Assert
		Assert.True(terminal.RemovesEscapeSequences);
		Assert.Null(terminal.PreStripPattern);
	}

	/// <summary>
	/// Verifies, for each text of the table, which texts the save question of the platforms is taken for: a text whose last line ends in a yes/no choice, <c>[Y/N]</c> or <c>(y/n)</c>, with at most a default answer and a
	/// colon behind it, and never a question without the choice or a choice that something else follows.
	/// </summary>
	/// <param name="text">The text the device printed.</param>
	/// <param name="isQuestion">Whether the text ends in the question of a save.</param>
	[Theory]
	[InlineData("The current configuration will be written to the device. Continue? [Y/N]:", true)]
	[InlineData("Are you sure to continue?[Y/N]", true)]
	[InlineData("continue? [y/n]", true)]
	[InlineData("Overwrite the file? (y/n)[n]:", true)]
	[InlineData("CONTINUE? [Y/N]:", true)]
	[InlineData("Continue [Y/N]:", true)]
	[InlineData("(Y/N) ", true)]
	[InlineData("Continue?", false)]
	[InlineData("Are you sure to continue?", false)]
	[InlineData("Continue? [Y/N]: later", false)]
	[InlineData("Choose [y/n] and continue? ", false)]
	[InlineData("Continue? [y/x]:", false)]
	[InlineData("Continue? [Y/N]:\r\n", false)]
	[InlineData("Continue? [Y/N]:\r\n<HUAWEI>", false)]
	[InlineData("Saving the configuration", false)]
	public void SaveQuestion_PatternOfTheDescription_TakesAYesNoChoiceAtTheEndOfTheText(string text, bool isQuestion)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(text);
		SaveSpec save = Assert.IsAssignableFrom<SaveSpec>(PlatformOf(VRP).Save);

		// Act
		bool matched = Regex.IsMatch(text, save.ConfirmPattern!, save.ConfirmPatternOptions);

		// Assert
		Assert.Equal(isQuestion, matched);
	}

	/// <summary>
	/// Verifies, for each text of the table, what the patterns of the dialog login of the platform of VRP take for the user-name question and the password question: the words with a colon at the end of the text, without regard to letter case, and never a text that goes on
	/// after it or lacks the ending.
	/// </summary>
	/// <param name="text">The text the device printed.</param>
	/// <param name="userName">Whether the text is the user-name question.</param>
	/// <param name="password">Whether the text is the password question.</param>
	[Theory]
	[InlineData("Username:", true, false)]
	[InlineData("USERNAME: ", true, false)]
	[InlineData("User name:", true, false)]
	[InlineData("login:", true, false)]
	[InlineData("Password:", false, true)]
	[InlineData("password: \t", false, true)]
	[InlineData("Username", false, false)]
	[InlineData("Username:\r\n", false, false)]
	[InlineData("Password", false, false)]
	public void DialogLogin_PatternsOfTheDescription_TakeTheTwoQuestionsAtTheEndOfTheText(string text, bool userName, bool password)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(text);
		DialogLoginSpec dialog = Assert.IsAssignableFrom<DialogLoginSpec>(PlatformOf(VRP).DialogLogin);

		// Act
		bool userNameMatched = Regex.IsMatch(text, dialog.UserNamePattern, RegexOptions.IgnoreCase);
		bool passwordMatched = Regex.IsMatch(text, dialog.PasswordPattern, RegexOptions.IgnoreCase);

		// Assert
		Assert.Equal(userName, userNameMatched);
		Assert.Equal(password, passwordMatched);
	}

	/// <summary>
	/// Verifies that the port-state profile of the platforms is the one profile of the vendor, with fixed literals: the status command, the diagnostic commands, the commands that shut a port down and bring it up, the patterns of the states (administratively down, up, down and
	/// disabled by the platform), the patterns of an interface that does not exist, and the pattern that finds the name of the port in a reply.
	/// </summary>
	/// <param name="key">The key of the platform.</param>
	[Theory]
	[InlineData("huawei")]
	[InlineData("huawei_vrpv8")]
	public void PortStateProfile_OfTheDrivers_IsTheProfileOfTheVendor(string key)
	{
		// Act
		PortStateProfile profile = ProfileOf(key);

		// Assert
		Assert.Equal("display interface {interface}", profile.StatusCommand);
		Assert.Equal(
			[
				"display interface {interface}",
				"display interface description {interface}",
				"display transceiver interface {interface} verbose",
				"display poe power-state interface {interface}",
				"display lldp neighbor interface {interface}",
				"display logbuffer | include {interface}",
			],
			profile.DiagnosticCommands);
		Assert.Equal(["interface {interface}", "shutdown"], profile.ShutdownCommands);
		Assert.Equal(["interface {interface}", "undo shutdown"], profile.NoShutdownCommands);
		Assert.Equal([@"current state\s*:\s*Administratively\s*DOWN"], profile.AdminDownPatterns);
		Assert.Equal([@"Line protocol current state\s*:\s*UP"], profile.OperUpPatterns);
		Assert.Equal([@"Line protocol current state\s*:\s*DOWN"], profile.OperDownPatterns);
		Assert.Equal([@"current state\s*:\s*ERROR DOWN"], profile.ErrDisabledPatterns);
		Assert.Equal(["Wrong parameter found", "Unrecognized command found"], profile.NotFoundPatterns);
		Assert.Equal(@"^(?<name>\S+) current state\s*:", profile.NamePattern);
		Assert.False(profile.EmptyReplyIsNotFound);
	}

	/// <summary>
	/// Verifies that the two platforms hold the very same profile object, not two equal copies: the description of VRPv8 is derived from the description of VRP, which holds the profile.
	/// </summary>
	[Fact]
	public void PortStateProfile_OfTheTwoPlatforms_IsOneInstance()
	{
		// Act
		PortStateProfile vrp = ProfileOf(VRP);
		PortStateProfile vrpv8 = ProfileOf(VRPV8);

		// Assert
		Assert.Same(vrp, vrpv8);
		Assert.Same(vrp, HuaweiPortStateProfile.Value);
	}

	/// <summary>
	/// Verifies that the port-state profile of the platforms comes with the drivers: a host that added a driver reads the profile of its platform from the registry, with the commit that VRPv8 needs derived from its commit model and not asked of the platform of VRP, and a
	/// host that did not add the drivers, or removed them again, has none.
	/// </summary>
	[Fact]
	public void PortStateProfile_OfTheDrivers_IsInTheRegistryOfAHostThatAddedThemAndOnlyThere()
	{
		// Act
		DeviceDriverRegistry added = RegistryOf(static drivers => drivers.AddHuaweiDrivers());
		DeviceDriverRegistry never = RegistryOf(null);
		DeviceDriverRegistry removed = RegistryOf(static drivers => drivers.AddHuaweiDrivers().RemoveHuaweiDrivers());
		ResolvedPortStateProfile? vrp = added.GetPortStateProfile(VRP);
		ResolvedPortStateProfile? alias = added.GetPortStateProfile(ALIAS);
		ResolvedPortStateProfile? vrpv8 = added.GetPortStateProfile(VRPV8);

		// Assert
		Assert.NotNull(vrp);
		Assert.NotNull(alias);
		Assert.NotNull(vrpv8);
		Assert.Same(vrp.Profile, alias.Profile);
		Assert.Same(vrp.Profile, vrpv8.Profile);
		Assert.False(vrp.CommitAfter);
		Assert.True(vrpv8.CommitAfter);
		Assert.False(vrp.SharedCandidate);
		Assert.False(vrpv8.SharedCandidate);
		Assert.Null(never.GetPortStateProfile(VRP));
		Assert.Null(never.GetPortStateProfile(VRPV8));
		Assert.Null(removed.GetPortStateProfile(VRP));
		Assert.Null(removed.GetPortStateProfile(VRPV8));
	}

	/// <summary>
	/// Verifies that the profile is part of the description of the platforms and not an attachment of the verbs: each description holds the entry under the key of the port-state profile, so a host that replaces the profile with the update verb of the profiles package finds
	/// one to replace.
	/// </summary>
	/// <param name="key">The key of the platform.</param>
	[Theory]
	[InlineData("huawei")]
	[InlineData("huawei_vrpv8")]
	public void PortStateProfile_OfTheDrivers_IsAnEntryOfTheDescriptionOfThePlatform(string key)
	{
		// Arrange
		PlatformDescriptor platform = PlatformOf(key);

		// Act
		bool found = platform.TryGetExtension("port-state", out PortStateProfile? profile);

		// Assert
		Assert.True(platform.Extensions.ContainsKey("port-state"));
		Assert.True(found);
		Assert.Equal("display interface {interface}", profile!.StatusCommand);
	}

	/// <summary>
	/// Verifies that the template platforms are what the drivers list for a device type: the driver of VRP lists the platform of its templates for both keys, and the driver of VRPv8 lists its own platform first and the one of VRP after it.
	/// </summary>
	/// <param name="key">The key.</param>
	/// <param name="expected">The platforms in order, comma separated.</param>
	[Theory]
	[InlineData("huawei", "huawei_vrp")]
	[InlineData("huawei_vrp", "huawei_vrp")]
	[InlineData("huawei_vrpv8", "huawei_vrpv8,huawei_vrp")]
	public void TemplatePlatforms_OfTheDrivers_AreThePlatformOfTheTemplatesWithTheFallback(string key, string expected)
	{
		// Arrange
		DeviceDriverRegistry registry = RegistryOf(static drivers => drivers.AddHuaweiDrivers());

		// Act
		string[] platforms = [.. registry.Resolve(key).GetTemplatePlatforms(key)];

		// Assert
		Assert.Equal(expected, string.Join(',', platforms));
	}

	/// <summary>
	/// Verifies, as the registry behaves, that the fallback of the driver of VRPv8 to the templates of VRP depends on how the drivers scope was changed: it is listed while the driver of VRPv8 stands alone or
	/// together with the driver of VRP; it is dropped when the driver of VRP is removed on its own after both were added, because the fallback names an alias of the removed driver; and adding the driver of VRP
	/// again does not give it back, because the registry only ever adds to what it dropped.
	/// </summary>
	/// <param name="sequence">The name of the sequence of verbs.</param>
	/// <param name="expected">The template platforms of the key <c>huawei_vrpv8</c> in order, separated by commas.</param>
	[Theory]
	[InlineData("AddVrpv8Only", "huawei_vrpv8,huawei_vrp")]
	[InlineData("AddBoth", "huawei_vrpv8,huawei_vrp")]
	[InlineData("AddBothRemoveVrp", "huawei_vrpv8")]
	[InlineData("AddBothRemoveVrpAddVrpAgain", "huawei_vrpv8")]
	public void TemplatePlatforms_OfTheVrpv8Driver_DependOnTheHistoryOfTheDriversScope(string sequence, string expected)
	{
		// Arrange
		Action<IDriversBuilder> configure = sequence switch
		{
			"AddVrpv8Only" => static drivers => drivers.AddHuaweiVrpv8Driver(),
			"AddBoth" => static drivers => drivers.AddHuaweiDrivers(),
			"AddBothRemoveVrp" => static drivers => drivers.AddHuaweiDrivers().RemoveHuaweiDriver(),
			"AddBothRemoveVrpAddVrpAgain" => static drivers => drivers.AddHuaweiDrivers().RemoveHuaweiDriver().AddHuaweiDriver(),
			_ => throw new ArgumentOutOfRangeException(nameof(sequence), sequence, "Unknown sequence."),
		};
		DeviceDriverRegistry registry = RegistryOf(configure);

		// Act
		string[] platforms = [.. registry.Resolve(VRPV8).GetTemplatePlatforms(VRPV8)];

		// Assert
		Assert.Equal(expected, string.Join(',', platforms));
	}

	/// <summary>
	/// Verifies that the family rules carry the family <c>vrp</c>, the pattern with the inline option for letter case, and the evidence that says why the line is volatile: the two rules of the package, each with its own pattern and its own text.
	/// </summary>
	[Fact]
	public void Rules_OfVrp_HaveTheFamilyThePatternAndTheEvidence()
	{
		// Act
		FamilyVolatileLineRule last = HuaweiConfigData.LastConfigurationRule;
		FamilyVolatileLineRule stamp = HuaweiConfigData.TimestampLineRule;

		// Assert
		Assert.Equal("vrp", last.Family.Name);
		Assert.Equal(@"(?i)^\s*!Last configuration was (?:updated|saved) at\b.*$", last.Pattern);
		Assert.Equal("VRP prints a comment with the time of the last change or save; it moves with every save.", last.Evidence);
		Assert.Equal("vrp", stamp.Family.Name);
		Assert.Equal(@"(?i)^\s*\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2}(?:\.\d{1,3})?\s?(?:[+-]\d{2}:\d{2})?\s*$", stamp.Pattern);
		Assert.Equal("VRP prints a time stamp on a line of its own inside the output; it differs on every read. Pinned by repository tests; no vendor document was found.", stamp.Evidence);
		Assert.Equal("vrp", HuaweiConfigData.Family.Name);
		Assert.Equal("vrp", HuaweiConfigData.FAMILY_NAME);
	}

	/// <summary>
	/// Verifies, for each line of the table, that the normalizer of a host that added both drivers drops it or keeps it as the row says, with one ordinary line on either side that is never touched: the two rules apply to the platforms of the vendor, to a device type that no
	/// platform describes, and to no other family.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	/// <param name="line">The line.</param>
	/// <param name="dropped">Whether the line is dropped.</param>
	[Theory]
	[MemberData(nameof(ShapeRows))]
	public void Normalize_OnAHostWithTheDrivers_DropsOrKeepsTheVolatileLines(string deviceType, string line, bool dropped)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(line);
		string input = $"hostname r1\n{line}\nend";

		// Act
		string normalized = NormalizerOf(static drivers => drivers.AddHuaweiDrivers()).Normalize(input, deviceType);

		// Assert
		Assert.Equal(dropped ? "hostname r1\nend" : $"hostname r1\n{line.TrimEnd()}\nend", normalized);
	}

	/// <summary>
	/// Verifies, for each line that a host with the drivers drops, that a host that added the driver of VRPv8 only and a host that added the driver of VRP only drop it too: every add verb puts the two rules in force, so neither host needs the other driver.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	/// <param name="line">The line.</param>
	[Theory]
	[MemberData(nameof(DroppedRows))]
	public void Normalize_OnAHostWithOneDriver_DropsTheSameLines(string deviceType, string line)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(line);
		string input = $"hostname r1\n{line}\nend";

		// Act
		string withVrp = NormalizerOf(static drivers => drivers.AddHuaweiDriver()).Normalize(input, deviceType);
		string withVrpv8 = NormalizerOf(static drivers => drivers.AddHuaweiVrpv8Driver()).Normalize(input, deviceType);

		// Assert
		Assert.Equal("hostname r1\nend", withVrp);
		Assert.Equal("hostname r1\nend", withVrpv8);
	}

	/// <summary>
	/// Verifies, for each line that a host with the drivers drops, that a host that did not add the drivers keeps it: the rule comes with the verbs of the package and with nothing else, and the device types of the vendor resolve to every family, which holds no rule that drops
	/// the line.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	/// <param name="line">The line.</param>
	[Theory]
	[MemberData(nameof(DroppedRows))]
	public void Normalize_OnAHostWithoutTheDrivers_KeepsEveryVolatileLine(string deviceType, string line)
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
	/// Verifies, for each line that a host with the drivers drops, that the normalizer made with the public constructor keeps it: that normalizer knows the built-in platforms of the core only, so it applies none of the data of a driver package.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	/// <param name="line">The line.</param>
	[Theory]
	[MemberData(nameof(DroppedRows))]
	public void Normalize_WithThePublicConstructor_KeepsEveryVolatileLine(string deviceType, string line)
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
	/// Verifies that a configuration text that holds both kinds of line is normalized to the text without them on a host with the drivers, for every device type of the vendor, and to the text with them on a host without the drivers, with the lines around them untouched.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	[Theory]
	[InlineData("huawei")]
	[InlineData("huawei_vrp")]
	[InlineData("huawei_vrpv8")]
	public void Normalize_OfAConfigWithBothKindsOfLine_DependsOnTheDriversOnly(string deviceType)
	{
		// Act
		string with = NormalizerOf(static drivers => drivers.AddHuaweiDrivers()).Normalize(WITH_VOLATILE_LINES, deviceType);
		string without = NormalizerOf(null).Normalize(WITH_VOLATILE_LINES, deviceType);

		// Assert
		Assert.Equal(STABLE_LINES, with);
		Assert.Equal(WITH_VOLATILE_LINES, without);
	}

	/// <summary>
	/// Verifies that an unknown device type, which applies every family, drops the volatile lines on a host with the drivers, and that a missing device type does too.
	/// </summary>
	[Fact]
	public void Normalize_ForAnUnknownOrMissingDeviceType_OnAHostWithTheDrivers_AppliesTheRulesOfEveryFamily()
	{
		// Arrange
		ConfigNormalizer normalizer = NormalizerOf(static drivers => drivers.AddHuaweiDrivers());

		// Act
		string unknown = normalizer.Normalize(WITH_VOLATILE_LINES, "unknown_device");
		string missing = normalizer.Normalize(WITH_VOLATILE_LINES, null);

		// Assert
		Assert.Equal(STABLE_LINES, unknown);
		Assert.Equal(STABLE_LINES, missing);
	}

	/// <summary>
	/// Verifies that the platform of VRP is the family <c>vrp</c> on a host with the driver and every family on a host without it, and that the platform of VRPv8 is every family either way: a line that only another family drops, here the line of a rule that a host wrote for another family, is kept for the
	/// device type of VRP while the driver is registered and dropped once it is not, and dropped for the device type of VRPv8 in both cases.
	/// </summary>
	[Fact]
	public void Normalize_OfALineOfAnotherFamily_ReachesTheDeviceTypeOfVrpOnlyWithoutTheDriverAndTheDeviceTypeOfVrpv8Always()
	{
		// Arrange
		FamilyVolatileLineRule otherFamilyRule = new(ConfigFamilyId.FromName("probe_rule_family"), @"^# probe \d+$", "A line of another family.");
		const string INPUT = "hostname r1\n# probe 5\nend";

		// Act
		string vrpWith = NormalizerOfHost(builder => builder
			.ConfigureDrivers(static drivers => drivers.AddHuaweiDrivers())
			.ConfigureConfigRules(rules => rules.AddFamilyVolatileLineRule(otherFamilyRule))).Normalize(INPUT, VRP);
		string vrpWithout = NormalizerOfHost(builder => builder.ConfigureConfigRules(rules => rules.AddFamilyVolatileLineRule(otherFamilyRule))).Normalize(INPUT, VRP);
		string vrpv8With = NormalizerOfHost(builder => builder
			.ConfigureDrivers(static drivers => drivers.AddHuaweiDrivers())
			.ConfigureConfigRules(rules => rules.AddFamilyVolatileLineRule(otherFamilyRule))).Normalize(INPUT, VRPV8);
		string vrpv8Without = NormalizerOfHost(builder => builder.ConfigureConfigRules(rules => rules.AddFamilyVolatileLineRule(otherFamilyRule))).Normalize(INPUT, VRPV8);

		// Assert
		Assert.Equal(INPUT, vrpWith);
		Assert.Equal("hostname r1\nend", vrpWithout);
		Assert.Equal("hostname r1\nend", vrpv8With);
		Assert.Equal("hostname r1\nend", vrpv8Without);
	}

	/// <summary>
	/// Verifies that the verb that removes both drivers takes the rules out with them: the normalizer of a host that added both drivers and removed them again hands out the text of a host that never added them, for the device type of each removed platform (which no platform
	/// describes any more), for a device type that no platform describes, and for two device types of platforms of other families (one of a family of its own, one of no family), and both kinds of line are kept.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	[Theory]
	[InlineData("huawei")]
	[InlineData("huawei_vrp")]
	[InlineData("huawei_vrpv8")]
	[InlineData("unknown_device")]
	[InlineData(ProbeDevices.OTHER_FAMILY)]
	[InlineData(ProbeDevices.NO_FAMILY)]
	public void Normalize_AfterBothDriversWereRemoved_GivesTheTextOfAHostThatNeverAddedThem(string deviceType)
	{
		// Arrange
		ConfigNormalizer never = NormalizerOf(null);
		ConfigNormalizer removed = NormalizerOf(static drivers => drivers.AddHuaweiDrivers().RemoveHuaweiDrivers());

		// Act
		string afterTheRemoval = removed.Normalize(WITH_VOLATILE_LINES, deviceType);

		// Assert
		Assert.Equal(never.Normalize(WITH_VOLATILE_LINES, deviceType), afterTheRemoval);
		Assert.Contains(LAST_SAVED, afterTheRemoval, StringComparison.Ordinal);
		Assert.Contains(STAMP, afterTheRemoval, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the rules are put back when a driver is added again after both were removed: every add verb puts the rules in force on every call, so the volatile lines are dropped again, for the device type of the driver that was added.
	/// </summary>
	[Fact]
	public void Normalize_AfterTheDriversWereRemovedAndOneWasAddedAgain_DropsTheVolatileLinesAgain()
	{
		// Arrange
		ConfigNormalizer again = NormalizerOf(static drivers => drivers.AddHuaweiDrivers().RemoveHuaweiDrivers().AddHuaweiVrpv8Driver());

		// Act
		string normalized = again.Normalize(WITH_VOLATILE_LINES, VRPV8);

		// Assert
		Assert.Equal(STABLE_LINES, normalized);
	}

	/// <summary>
	/// Verifies that the verbs that remove one driver leave the rules in force: after the removal of the driver of VRP, or of the driver of VRPv8, or after the removal of either from a host that added only it, the volatile lines are still dropped for the device types of the
	/// vendor, which resolve to the platform that is left or to every family, and the two rules are still effective items in the feature log.
	/// </summary>
	/// <param name="verb">The name of the verb sequence.</param>
	[Theory]
	[InlineData("RemoveVrp")]
	[InlineData("RemoveVrpv8")]
	[InlineData("AddAndRemoveVrp")]
	[InlineData("AddAndRemoveVrpv8")]
	public void Normalize_AfterASingleRemoveVerb_StillDropsTheVolatileLines(string verb)
	{
		// Arrange
		Action<IDriversBuilder> configure = verb switch
		{
			"RemoveVrp" => static drivers => drivers.AddHuaweiDrivers().RemoveHuaweiDriver(),
			"RemoveVrpv8" => static drivers => drivers.AddHuaweiDrivers().RemoveHuaweiVrpv8Driver(),
			"AddAndRemoveVrp" => static drivers => drivers.AddHuaweiDriver().RemoveHuaweiDriver(),
			"AddAndRemoveVrpv8" => static drivers => drivers.AddHuaweiVrpv8Driver().RemoveHuaweiVrpv8Driver(),
			_ => throw new ArgumentOutOfRangeException(nameof(verb), verb, "Unknown sequence."),
		};
		ConfigNormalizer normalizer = NormalizerOf(configure);
		CatalogView catalog = CatalogOf(configure);

		// Act
		string forVrp = normalizer.Normalize(WITH_VOLATILE_LINES, VRP);
		string forVrpv8 = normalizer.Normalize(WITH_VOLATILE_LINES, VRPV8);

		// Assert
		Assert.Equal(STABLE_LINES, forVrp);
		Assert.Equal(STABLE_LINES, forVrpv8);
		Assert.Equal(2, catalog.Effective.Count(IsFamilyRule));
	}

	/// <summary>
	/// Verifies that the verb that removes both drivers takes out the two rules of the package and nothing else: a rule of the host for the same family, with another pattern, and the built-in patterns stay in force, while the volatile lines of the package come back. The removed
	/// platforms resolve to every family, so the rule of the host and the built-in uptime pattern reach their device types.
	/// </summary>
	[Fact]
	public void Normalize_AfterBothDriversWereRemoved_KeepsTheRuleOfTheHostAndTheBuiltInPatterns()
	{
		// Arrange
		FamilyVolatileLineRule hostRule = new(ConfigFamilyId.FromName("vrp"), @"^# custom \d+$", "A line of the host.");
		const string INPUT = "hostname r1\n# custom 5\n# uptime 12 days\n" + LAST_SAVED + "\nend";
		ConfigNormalizer normalizer = NormalizerOfHost(builder => builder
			.ConfigureDrivers(static drivers => drivers.AddHuaweiDrivers())
			.ConfigureConfigRules(rules => rules.AddFamilyVolatileLineRule(hostRule))
			.ConfigureDrivers(static drivers => drivers.RemoveHuaweiDrivers()));

		// Act
		string forTheRemovedPlatform = normalizer.Normalize(INPUT, VRP);
		string forAnotherFamily = normalizer.Normalize(INPUT, ProbeDevices.OTHER_FAMILY);

		// Assert
		Assert.Equal("hostname r1\n" + LAST_SAVED + "\nend", forTheRemovedPlatform);
		Assert.Equal("hostname r1\n# custom 5\n" + LAST_SAVED + "\nend", forAnotherFamily);
	}

	/// <summary>
	/// Verifies that the rules of the package are not built-in rules: a host that added the drivers and then took the built-in volatile-line rules out still drops the volatile lines of a VRP configuration, while the built-in rules are gone (the line that the built-in pattern of
	/// uptime pattern drops is kept, for a device type of another family as for the platform).
	/// </summary>
	[Fact]
	public void Normalize_AfterTheBuiltInRulesWereRemoved_StillDropsTheVolatileLinesOfAVrpConfig()
	{
		// Arrange
		const string INPUT = "# uptime 12 days\n" + LAST_SAVED + "\n" + STAMP + "\nsysname r1";
		ConfigNormalizer normalizer = NormalizerOfHost(static builder => builder
			.ConfigureDrivers(static drivers => drivers.AddHuaweiDrivers())
			.ConfigureConfigRules(static rules => rules.RemoveBuiltInVolatileLineRules()));

		// Act
		string forHuawei = normalizer.Normalize(INPUT, VRP);
		string forAnotherFamily = normalizer.Normalize(INPUT, ProbeDevices.OTHER_FAMILY);

		// Assert
		Assert.Equal("# uptime 12 days\nsysname r1", forHuawei);
		Assert.Equal(INPUT, forAnotherFamily);
	}

	/// <summary>
	/// Documents a limitation of the removal: the remove verb of the drivers scope takes out the driver and not the two rules of the package, so for the device type of the removed platform, which now resolves to every family, the volatile lines are still dropped as before the
	/// call, and both family rules are still in force in the feature log. A host that wants the rules withdrawn with the drivers calls <see cref="HuaweiDriverExtensions.RemoveHuaweiDrivers"/>, which the other tests of this class cover.
	/// </summary>
	[Fact]
	public void Normalize_AfterTheCoreRemoveOfTheDrivers_StillDropsTheVolatileLines_DocumentedLimitationUseRemoveHuaweiDrivers()
	{
		// Arrange
		ConfigNormalizer present = NormalizerOf(static drivers => drivers.AddHuaweiDrivers());
		ConfigNormalizer coreRemoved = NormalizerOf(static drivers => drivers.AddHuaweiDrivers().Remove(HOST_OWNER, VRP).Remove(HOST_OWNER, VRPV8));
		CatalogView catalog = CatalogOf(static drivers => drivers.AddHuaweiDrivers().Remove(HOST_OWNER, VRP).Remove(HOST_OWNER, VRPV8));

		// Act
		string afterTheCoreRemove = coreRemoved.Normalize(WITH_VOLATILE_LINES, VRP);

		// Assert
		Assert.Equal(present.Normalize(WITH_VOLATILE_LINES, VRP), afterTheCoreRemove);
		Assert.Equal(STABLE_LINES, afterTheCoreRemove);
		Assert.Equal(2, catalog.Effective.Count(IsFamilyRule));
		Assert.Null(RegistryOf(static drivers => drivers.AddHuaweiDrivers().Remove(HOST_OWNER, VRP).Remove(HOST_OWNER, VRPV8)).GetPortStateProfile(VRP));
	}

	/// <summary>
	/// Documents the same limitation for the group verb of the drivers scope: <c>RemoveGroup</c> takes the drivers out by the name of their group and not the two rules of the package, so for the device types of the removed platforms, which now resolve to every family, the
	/// volatile lines are dropped as they were before the call, and both family rules are still in force in the feature log. <see cref="HuaweiDriverExtensions.RemoveHuaweiDrivers"/> withdraws them.
	/// </summary>
	[Fact]
	public void Normalize_AfterTheCoreRemoveGroupOfTheDrivers_StillDropsTheVolatileLines_DocumentedLimitationUseRemoveHuaweiDrivers()
	{
		// Arrange
		ConfigNormalizer present = NormalizerOf(static drivers => drivers.AddHuaweiDrivers());
		ConfigNormalizer groupRemoved = NormalizerOf(static drivers => drivers.AddHuaweiDrivers().RemoveGroup(HOST_OWNER, "Huawei"));
		CatalogView catalog = CatalogOf(static drivers => drivers.AddHuaweiDrivers().RemoveGroup(HOST_OWNER, "Huawei"));

		// Act
		string afterTheCoreRemoveGroup = groupRemoved.Normalize(WITH_VOLATILE_LINES, VRP);

		// Assert
		Assert.Equal(present.Normalize(WITH_VOLATILE_LINES, VRP), afterTheCoreRemoveGroup);
		Assert.Equal(STABLE_LINES, afterTheCoreRemoveGroup);
		Assert.Equal(STABLE_LINES, groupRemoved.Normalize(WITH_VOLATILE_LINES, VRPV8));
		Assert.Equal(2, catalog.Effective.Count(IsFamilyRule));
		Assert.Null(RegistryOf(static drivers => drivers.AddHuaweiDrivers().RemoveGroup(HOST_OWNER, "Huawei")).GetPortStateProfile(VRPV8));
	}

	/// <summary>
	/// Verifies the configuration hash of one text whose volatile lines are written in several shapes (the comment of the last save and of the last update, one of them indented, and the time stamp bare, with a fraction and with an offset), against the literals that the code before
	/// the rules moved into this package produced, for each device type of a host with the drivers: the device types of the vendor and the ones that apply every family drop the four lines and hash like the stable lines alone, and the other families keep them.
	/// </summary>
	/// <param name="deviceType">The device type; <see langword="null"/> applies every family.</param>
	/// <param name="expected">The pinned hash.</param>
	[Theory]
	[InlineData("huawei", LINES_DROPPED)]
	[InlineData("HUAWEI", LINES_DROPPED)]
	[InlineData("huawei_vrp", LINES_DROPPED)]
	[InlineData("huawei_vrpv8", LINES_DROPPED)]
	[InlineData(null, LINES_DROPPED)]
	[InlineData("something_new", LINES_DROPPED)]
	[InlineData(ProbeDevices.OTHER_FAMILY, LINES_KEPT)]
	[InlineData(ProbeDevices.NO_FAMILY, LINES_KEPT)]
	public void ComputeNormalized_OnAHostWithTheDrivers_IsThePinnedHashOfTheCodeBeforeTheMove(string? deviceType, string expected)
	{
		// Act
		string hash = ConfigHash.ComputeNormalized(HASHED_TEXT, deviceType, NormalizerOf(static drivers => drivers.AddHuaweiDrivers()));

		// Assert
		Assert.Equal(expected, hash);
	}

	/// <summary>
	/// Verifies that the same text hashes differently on a host without the drivers, whose device types of the vendor apply no rule of the package: it keeps the four lines and gets the pinned hash of the text that keeps them, which is the hash that a device type of a family
	/// without such a rule gets; and that the text without the four lines hashes to the hash of the text that dropped them.
	/// </summary>
	[Fact]
	public void ComputeNormalized_OnAHostWithoutTheDrivers_KeepsTheLinesAndHashesDifferently()
	{
		// Act
		string without = ConfigHash.ComputeNormalized(HASHED_TEXT, VRP, NormalizerOf(null));
		string withTheDrivers = ConfigHash.ComputeNormalized(HASHED_TEXT, VRP, NormalizerOf(static drivers => drivers.AddHuaweiDrivers()));
		string stable = ConfigHash.ComputeNormalized(HASHED_TEXT_WITHOUT_THE_LINES, VRP, NormalizerOf(null));
		string publicConstructor = ConfigHash.ComputeNormalized(HASHED_TEXT, VRP, new ConfigNormalizer());

		// Assert
		Assert.Equal(LINES_KEPT, without);
		Assert.Equal(LINES_KEPT, publicConstructor);
		Assert.NotEqual(withTheDrivers, without);
		Assert.Equal(LINES_DROPPED, withTheDrivers);
		Assert.Equal(LINES_DROPPED, stable);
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
