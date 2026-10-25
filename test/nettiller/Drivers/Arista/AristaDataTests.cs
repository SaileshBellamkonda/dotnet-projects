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
public sealed class AristaDataTests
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

	/// <summary>
	/// Verifies the fingerprint of the platform with fixed literals: one signature, the reply to <c>show version</c> read as a command reply, matched without regard to letter case and culture, with the two words as whole words, at the priority of a fingerprint that only the
	/// platform prints.
	/// </summary>
	[Fact]
	public void Detection_OfThePlatform_HoldsTheShowVersionSignatureAtTheSpecificPriority()
	{
		// Arrange
		PlatformDescriptor platform = PlatformOf();

		// Assert
		DetectionSignature banner = Assert.Single(platform.Detection);
		Assert.Equal(DetectionSource.Command, banner.Source);
		Assert.Equal("show version", banner.Command);
		Assert.Equal(@"\b(?:Arista|vEOS)\b", banner.Pattern);
		Assert.Equal(RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, banner.Options);
		Assert.Equal(90, banner.Priority);
		Assert.Equal(90, DetectionSignature.SPECIFIC_PRIORITY);
	}

	/// <summary>
	/// Verifies the detection end to end for each reply to <c>show version</c> of the table: the registry of a host that added the driver reports the platform at the accuracy of a fingerprint that only the platform prints for the replies that identify it and no candidate of
	/// this platform for the look-alikes, and the registry of a host that did not add the driver reports no candidate of this platform for any of them, because the detector reads the fingerprints from the descriptions of the registry only; the built-in platform of the core that
	/// fingerprints the reply of IOS is reported either way.
	/// </summary>
	/// <param name="reply">The reply of the device to <c>show version</c>.</param>
	/// <param name="candidates">The candidates of a host with the driver as "device type:accuracy", comma separated, in the order reported; empty for none.</param>
	/// <param name="withoutTheDriver">The candidates of a host without the driver in the same form.</param>
	/// <returns>A task that completes when the checks are done.</returns>
	[Theory]
	[MemberData(nameof(ReplyRows))]
	public async Task Detect_AReplyToShowVersion_IsReportedOnlyByAHostThatAddedTheDriver(string reply, string candidates, string withoutTheDriver)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(reply);
		ArgumentNullException.ThrowIfNull(candidates);
		ArgumentNullException.ThrowIfNull(withoutTheDriver);
		DeviceDriverRegistry with = RegistryOf(static drivers => drivers.AddAristaDriver());
		DeviceDriverRegistry without = RegistryOf(null);

		// Act
		DeviceTypeDetectionResult found = await DetectAsync(with, reply);
		DeviceTypeDetectionResult missed = await DetectAsync(without, reply);

		// Assert
		Assert.Equal(candidates, string.Join(',', found.Candidates.Select(static candidate => $"{candidate.DeviceType}:{candidate.Accuracy}")));
		Assert.Equal(candidates.Length == 0 ? null : candidates[..candidates.IndexOf(':', StringComparison.Ordinal)], found.BestMatch);
		Assert.Equal(withoutTheDriver, string.Join(',', missed.Candidates.Select(static candidate => $"{candidate.DeviceType}:{candidate.Accuracy}")));
		Assert.NotEqual("arista_eos", missed.BestMatch);
	}

	/// <summary>
	/// Verifies the description of the platform with fixed literals: the name <c>arista_eos</c>, no alias, the config family <c>eos</c> (so the family is the one of this platform and not every family), the two logins that the platform accepts (the login of the transport and
	/// the dialog in the session), no template platform of its own (the template platform is the name), no fallback and no file transfer platform.
	/// </summary>
	[Fact]
	public void Descriptor_OfThePlatform_HasTheNameNoAliasTheFamilyTheLoginsAndTheTemplatePlatform()
	{
		// Arrange
		PlatformDescriptor platform = PlatformOf();
		DeviceDriverRegistry registry = RegistryOf(static drivers => drivers.AddAristaDriver());

		// Act
		string[] templatePlatforms = [.. registry.Resolve(DEVICE_TYPE).GetTemplatePlatforms(DEVICE_TYPE)];

		// Assert
		Assert.Equal("arista_eos", platform.Name);
		Assert.Empty(platform.Aliases);
		Assert.Equal("eos", platform.ConfigFamily.Name);
		Assert.NotEqual(ConfigFamilyId.All, platform.ConfigFamily);
		Assert.Equal([TransportLoginStyle.TransportAuthenticated, TransportLoginStyle.InBandDialog], platform.AcceptedLogins);
		Assert.Null(platform.TemplatePlatform);
		Assert.Empty(platform.TemplateFallbackPlatforms);
		Assert.Null(platform.FileTransferPlatform);
		Assert.Equal(["arista_eos"], templatePlatforms);
		Assert.Empty(platform.Validate());
	}

	/// <summary>
	/// Verifies the dialog login of the platform with fixed literals: the patterns of the user-name and password questions, no prompt pattern, the four refusals, no message of a missing password, both answers written with a carriage return, and no question that the dialog
	/// answers.
	/// </summary>
	[Fact]
	public void Descriptor_OfThePlatform_HasTheDialogLoginLiterals()
	{
		// Arrange
		DialogLoginSpec dialog = Assert.IsAssignableFrom<DialogLoginSpec>(PlatformOf().DialogLogin);

		// Assert
		Assert.Equal(@"(?:user[ \t]?name|user|(?<!last[ \t])login)[^\r\n:]{0,40}:[ \t]*\z", dialog.UserNamePattern);
		Assert.Equal(@"(?:password|passcode)[^\r\n:]{0,40}:[ \t]*\z", dialog.PasswordPattern);
		Assert.Null(dialog.PromptPattern);
		Assert.Equal(
			[
				@"login[ \t]+(?:incorrect|invalid|failed)",
				@"authentication[ \t]+(?:failed|failure|fail)",
				@"access[ \t]+denied",
				@"bad[ \t]+(?:passwords|secrets)",
			],
			dialog.RefusalPatterns);
		Assert.Null(dialog.NoPasswordPattern);
		Assert.Equal("\r", dialog.UserNameTerminator);
		Assert.Equal("\r", dialog.PasswordTerminator);
		Assert.Empty(dialog.Questions);
	}

	/// <summary>
	/// Verifies, for each text of the table, which texts the user-name question of the dialog login takes, in any letter case as the engine reads it: the word <c>login</c>, <c>user</c> or <c>user name</c>, at most forty characters that are no colon and no line end, a colon and blanks at
	/// the end of the text, and not the word of the last-login banner.
	/// </summary>
	/// <param name="text">The text.</param>
	/// <param name="expected">Whether the text is the question.</param>
	[Theory]
	[InlineData("login: ", true)]
	[InlineData("\r\nLogin:", true)]
	[InlineData("Username: ", true)]
	[InlineData("USERNAME:   ", true)]
	[InlineData("User name: ", true)]
	[InlineData("User\tName:", true)]
	[InlineData("user: ", true)]
	[InlineData("Username (admin): ", true)]
	[InlineData("Last login: Mon Jan  1 00:00:00 2030 from 10.0.0.1\r\nUsername: ", true)]
	[InlineData("last  login: ", true)]
	[InlineData("login", false)]
	[InlineData("login: x", false)]
	[InlineData("username\r\n:", false)]
	[InlineData("Enter your name: ", false)]
	[InlineData("Last login: ", false)]
	[InlineData("LAST\tlogin: ", false)]
	[InlineData("Username is required to continue the session for the device before the end: ", false)]
	[InlineData("Password: ", false)]
	[InlineData("", false)]
	public void DialogLogin_UserNameQuestion_TakesTheWordAndAColonAtTheEndOfTheText(string text, bool expected)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(text);
		DialogLoginSpec dialog = Assert.IsAssignableFrom<DialogLoginSpec>(PlatformOf().DialogLogin);

		// Act
		bool matched = Regex.IsMatch(text, dialog.UserNamePattern, RegexOptions.IgnoreCase, TimeSpan.FromSeconds(2));

		// Assert
		Assert.Equal(expected, matched);
	}

	/// <summary>
	/// Verifies, for each text of the table, which texts the password question of the dialog login takes, in any letter case as the engine reads it: the word <c>password</c> or <c>passcode</c>, at most forty characters that are no colon and no line end, a colon and blanks at
	/// the end of the text.
	/// </summary>
	/// <param name="text">The text.</param>
	/// <param name="expected">Whether the text is the question.</param>
	[Theory]
	[InlineData("Password: ", true)]
	[InlineData("password:", true)]
	[InlineData("PASSWORD:   ", true)]
	[InlineData("Passcode: ", true)]
	[InlineData("Password for netops: ", true)]
	[InlineData("\r\nThe password: expires in three days\r\nPassword: ", true)]
	[InlineData("Password", false)]
	[InlineData("Password: x", false)]
	[InlineData("Pass word:", false)]
	[InlineData("password\r\n:", false)]
	[InlineData("Password for a user whose name is far too long to fit in forty characters: ", false)]
	[InlineData("login: ", false)]
	[InlineData("", false)]
	public void DialogLogin_PasswordQuestion_TakesTheWordAndAColonAtTheEndOfTheText(string text, bool expected)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(text);
		DialogLoginSpec dialog = Assert.IsAssignableFrom<DialogLoginSpec>(PlatformOf().DialogLogin);

		// Act
		bool matched = Regex.IsMatch(text, dialog.PasswordPattern, RegexOptions.IgnoreCase, TimeSpan.FromSeconds(2));

		// Assert
		Assert.Equal(expected, matched);
	}

	/// <summary>
	/// Verifies, for each text of the table, which texts the refusals of the dialog login take, in any letter case as the engine reads it: a login that is incorrect, invalid or failed, an authentication that failed, an access that is
	/// denied, and a plural of passwords or secrets that is bad.
	/// </summary>
	/// <param name="text">The text.</param>
	/// <param name="refused">Whether one of the four refusals takes the text.</param>
	[Theory]
	[InlineData("Login incorrect", true)]
	[InlineData("login  invalid", true)]
	[InlineData("LOGIN FAILED", true)]
	[InlineData("% Authentication failed", true)]
	[InlineData("authentication failure", true)]
	[InlineData("Authentication fail", true)]
	[InlineData("Access denied", true)]
	[InlineData("Bad passwords", true)]
	[InlineData("Bad secrets", true)]
	[InlineData("Login successful", false)]
	[InlineData("Last login: Mon Jan  1", false)]
	[InlineData("authentication", false)]
	[InlineData("Bad password", false)]
	[InlineData("accessdenied", false)]
	[InlineData("Password required", false)]
	[InlineData("", false)]
	public void DialogLogin_Refusals_TakeTheTextsOfTheDevice(string text, bool refused)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(text);
		DialogLoginSpec dialog = Assert.IsAssignableFrom<DialogLoginSpec>(PlatformOf().DialogLogin);

		// Act
		bool refusedMatched = dialog.RefusalPatterns.Any(pattern => Regex.IsMatch(text, pattern, RegexOptions.IgnoreCase, TimeSpan.FromSeconds(2)));

		// Assert
		Assert.Equal(refused, refusedMatched);
	}

	/// <summary>
	/// Verifies the prompt and the terminal of the platform with fixed literals: the three terminators (the hash, the angle bracket and the dollar sign of a shell), no pattern of the prompt as a whole, the whole host name as the base prompt, found after the setup, the reply
	/// prompt trusted, the three mode rules in the order the prompt is tried (configuration, privileged, user), and a terminal that strips escape sequences and nothing else of its own.
	/// </summary>
	[Fact]
	public void Descriptor_OfThePlatform_HasThePromptTheModeRulesAndTheTerminal()
	{
		// Arrange
		PlatformDescriptor platform = PlatformOf();

		// Assert
		Assert.Equal(["#", ">", "$"], platform.Prompt.Terminators);
		Assert.Null(platform.Prompt.Pattern);
		Assert.Equal(RegexOptions.None, platform.Prompt.PatternOptions);
		Assert.Null(platform.Prompt.BasePromptMaxLength);
		Assert.Null(platform.Prompt.BasePromptStrip);
		Assert.Null(platform.Prompt.BasePromptLead);
		Assert.True(platform.Prompt.TrustsReplyPrompt);
		Assert.True(platform.Prompt.BasePromptAfterSetup);
		Assert.False(platform.Prompt.RebaseOnModeChange);
		Assert.False(platform.Prompt.BlankLineBeforePrompt);
		Assert.Equal(3, platform.Prompt.Modes.Count);
		Assert.Equal(PlatformMode.Config, platform.Prompt.Modes[0].Mode);
		Assert.Equal(@"\(conf[^()\r\n]*\)#[ \t]*\z", platform.Prompt.Modes[0].Pattern);
		Assert.Equal(RegexOptions.None, platform.Prompt.Modes[0].Options);
		Assert.Equal(PlatformMode.Enable, platform.Prompt.Modes[1].Mode);
		Assert.Equal(@"#[ \t]*\z", platform.Prompt.Modes[1].Pattern);
		Assert.Equal(RegexOptions.None, platform.Prompt.Modes[1].Options);
		Assert.Equal(PlatformMode.User, platform.Prompt.Modes[2].Mode);
		Assert.Equal(@">[ \t]*\z", platform.Prompt.Modes[2].Pattern);
		Assert.Equal(RegexOptions.None, platform.Prompt.Modes[2].Options);
		Assert.True(platform.Terminal.RemovesEscapeSequences);
		Assert.Null(platform.Terminal.PreStripPattern);
		Assert.Equal("vt100", platform.Terminal.TermType);
		Assert.Equal(511, platform.Terminal.PtyColumns);
		Assert.Equal(1000, platform.Terminal.PtyRows);
		Assert.Equal("\n", platform.Terminal.EnterSequence);
		Assert.Null(platform.Terminal.LinefeedPattern);
		Assert.Equal("\u0003", platform.Terminal.InterruptSequence);
		Assert.Null(platform.Terminal.LoginNameSuffix);
		Assert.Equal("exit", platform.Terminal.LogoutCommand);
	}

	/// <summary>
	/// Verifies the enable, the configuration mode, the retrieval, the save, the rejections and the commit model of the platform with fixed literals: the command that raises the privilege, the pattern of its secret question (case-insensitive), the command that lowers it, the
	/// command that enters the configuration mode and the pattern it is read to, the command that leaves it, the two commands that read the configuration, the save that is run in the privileged mode after a prompt probe, with no question and no success marker, the three
	/// patterns of a rejection and the immediate commit model.
	/// </summary>
	[Fact]
	public void Descriptor_OfThePlatform_HasTheEnableTheConfigurationModeTheRetrievalTheSaveAndTheRejections()
	{
		// Arrange
		PlatformDescriptor platform = PlatformOf();
		EnableSpec enable = Assert.IsAssignableFrom<EnableSpec>(platform.Enable);
		ConfigSpec config = Assert.IsAssignableFrom<ConfigSpec>(platform.Config);
		SaveSpec save = Assert.IsAssignableFrom<SaveSpec>(platform.Save);

		// Assert
		Assert.Equal("enable", enable.Command);
		Assert.Equal(@"password[^\r\n]*:[ \t]*\z", enable.SecretPattern);
		Assert.Equal(RegexOptions.IgnoreCase, enable.SecretPatternOptions);
		Assert.Equal("disable", enable.ExitCommand);
		Assert.Equal("configure terminal", config.EnterCommand);
		Assert.Equal(@"\(conf[^()\r\n]*\)#[ \t]*\z", config.EnterExpect);
		Assert.Equal(RegexOptions.None, config.EnterExpectOptions);
		Assert.Equal("end", config.ExitCommand);
		Assert.Null(config.ExitExpect);
		Assert.False(config.IsEnableMode);
		Assert.Equal(PlatformMode.Config, config.TargetMode);
		Assert.Equal("show running-config", platform.Retrieval.RunningCommand);
		Assert.Equal("show startup-config", platform.Retrieval.StartupCommand);
		Assert.Equal("copy running-config startup-config", save.Command);
		Assert.Equal(PlatformMode.Enable, save.RunsIn);
		Assert.True(save.ProbePromptFirst);
		Assert.False(save.LeavesMode);
		Assert.False(save.Confirm);
		Assert.Null(save.ConfirmPattern);
		Assert.Equal(string.Empty, save.ConfirmResponse);
		Assert.Empty(save.SuccessPatterns);
		Assert.False(save.EmptyReplyIsSuccess);
		Assert.Equal(CommitModel.Immediate, platform.Commit.Model);
		Assert.Null(platform.Commit.Command);
		Assert.Equal(3, platform.ErrorPatterns.Count);
		Assert.Equal(@"^[ \t]*% *(?:Invalid input|Invalid command|Incomplete\b|Ambiguous command)", platform.ErrorPatterns[0].Pattern);
		Assert.Equal(ErrorScope.ConfigLine, platform.ErrorPatterns[0].Scope);
		Assert.Equal(@"^[ \t]*% *(?:Invalid input|Invalid command|Incomplete\b|Ambiguous command)", platform.ErrorPatterns[1].Pattern);
		Assert.Equal(ErrorScope.Save, platform.ErrorPatterns[1].Scope);
		Assert.Equal(@"^[ \t]*% *Error\b", platform.ErrorPatterns[2].Pattern);
		Assert.Equal(ErrorScope.Save, platform.ErrorPatterns[2].Scope);
		Assert.All(platform.ErrorPatterns, static pattern => Assert.Equal(RegexOptions.Multiline, pattern.Options));
		Assert.All(platform.ErrorPatterns, static pattern => Assert.Equal(PatternOrigin.Transcript, pattern.Origin));
	}

	/// <summary>
	/// Verifies the remaining timing of the platform with fixed literals: nothing of the timing is set but the preparation time of twenty seconds, so every other wait is the default of the engine.
	/// </summary>
	[Fact]
	public void Descriptor_OfThePlatform_HasTheDefaultTimingButThePreparationTime()
	{
		// Arrange
		TimingSpec timing = PlatformOf().Timing;

		// Assert
		Assert.Equal(TimeSpan.FromMilliseconds(200), timing.SetupSettle);
		Assert.Equal(TimeSpan.FromMilliseconds(200), timing.ModeCheckSettle);
		Assert.Equal(TimeSpan.Zero, timing.CommandSettle);
		Assert.Equal(TimeSpan.FromSeconds(20), timing.PreparationTimeout);
		Assert.Equal(TimeSpan.FromSeconds(120), timing.CommitTimeout);
		Assert.Equal(TimeSpan.FromSeconds(100), timing.SaveTimeout);
		Assert.Equal(TimeSpan.FromSeconds(100), timing.ConfigRetrievalTimeout);
	}

	/// <summary>
	/// Verifies, for each text of the table, which texts the prompt rules of the platform take for the mode: the configuration prompt (also of a configuration session), the privileged prompt (also with the name of a pending session in parentheses), the user prompt and
	/// the shell prompt, each only at the end of the text and followed by blanks only, in the case written, so a line of output that merely contains a hash, a chunk that stops before the hash and a prompt that is followed by text are not a prompt of the mode.
	/// </summary>
	/// <param name="text">The text.</param>
	/// <param name="expected">The mode, or <see langword="null"/> when no rule takes the text.</param>
	[Theory]
	[InlineData("arista1>", PlatformMode.User)]
	[InlineData("arista1> ", PlatformMode.User)]
	[InlineData("arista1>\t ", PlatformMode.User)]
	[InlineData("arista1#", PlatformMode.Enable)]
	[InlineData("arista1# ", PlatformMode.Enable)]
	[InlineData("arista1#\t", PlatformMode.Enable)]
	[InlineData("show version\r\narista1#", PlatformMode.Enable)]
	[InlineData("arista1(s1)#", PlatformMode.Enable)]
	[InlineData("arista1(s2)# ", PlatformMode.Enable)]
	[InlineData("arista1(config)#", PlatformMode.Config)]
	[InlineData("arista1(config)# ", PlatformMode.Config)]
	[InlineData("arista1(config)#\t ", PlatformMode.Config)]
	[InlineData("arista1(config-if-Et1)# ", PlatformMode.Config)]
	[InlineData("arista1(config-s-s1)#", PlatformMode.Config)]
	[InlineData("arista1(config-s-s1-if-Et1)#", PlatformMode.Config)]
	[InlineData("loc1-core01-very-long-name(config-router-bgp)#", PlatformMode.Config)]
	[InlineData("arista1(conf)#", PlatformMode.Config)]
	[InlineData("arista1(config)#\r\n", null)]
	[InlineData("arista1(config)#\n", null)]
	[InlineData("arista1(config)# show", null)]
	[InlineData("arista1# show", null)]
	[InlineData("arista1>x", null)]
	[InlineData("arista1(Config)#", PlatformMode.Enable)]
	[InlineData("arista1(CONFIG)#", PlatformMode.Enable)]
	[InlineData("arista1(con)#", PlatformMode.Enable)]
	[InlineData("arista1(config", null)]
	[InlineData("arista1(config)", null)]
	[InlineData("arista1(config(x))#", PlatformMode.Enable)]
	[InlineData("arista1(config\r\n-if)#", PlatformMode.Enable)]
	[InlineData("arista1(config\n-if)#", PlatformMode.Enable)]
	[InlineData("arista1#\r\nshow", null)]
	[InlineData("[admin@arista1 ~]$ ", null)]
	[InlineData("no prompt at all", null)]
	[InlineData("", null)]
	public void Modes_OfThePlatform_TakeOnlyAPromptAtTheEndOfTheTextWithBlanksAfterIt(string text, PlatformMode? expected)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(text);
		PromptSpec spec = PlatformOf().Prompt;

		// Act
		PlatformMode? mode = spec.Modes.FirstOrDefault(rule => Regex.IsMatch(text, rule.Pattern, rule.Options, TimeSpan.FromSeconds(2)))?.Mode;

		// Assert
		Assert.Equal(expected, mode);
	}

	/// <summary>
	/// Verifies, for each text of the table, which texts the enter of the configuration mode is read to: a configuration prompt at the end of the text, with blanks after it, in the case written, and nothing else.
	/// </summary>
	/// <param name="text">The text.</param>
	/// <param name="expected">Whether the read ends there.</param>
	[Theory]
	[InlineData("configure terminal\r\narista1(config)#", true)]
	[InlineData("configure terminal\r\narista1(config)# ", true)]
	[InlineData("configure terminal\r\narista1(config)#\t ", true)]
	[InlineData("configure session s1\r\narista1(config-s-s1)# ", true)]
	[InlineData("configure terminal\r\nloc1-core01-very-long-name(config)#", true)]
	[InlineData("(config)#", true)]
	[InlineData("(conf)#", true)]
	[InlineData("configure terminal\r\n% Invalid input\r\narista1>", false)]
	[InlineData("configure terminal\r\narista1(s1)#", false)]
	[InlineData("arista1(config)#\r\nshow version", false)]
	[InlineData("arista1(config)#\r\n", false)]
	[InlineData("arista1(config)# x", false)]
	[InlineData("arista1(Config)#", false)]
	[InlineData("arista1(config(x))#", false)]
	[InlineData("arista1(config\r\n)#", false)]
	[InlineData("arista1(config)", false)]
	[InlineData("arista1#", false)]
	[InlineData("", false)]
	public void Config_EnterOfThePlatform_IsReadToAConfigurationPromptAtTheEndOfTheText(string text, bool expected)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(text);
		ConfigSpec config = Assert.IsAssignableFrom<ConfigSpec>(PlatformOf().Config);

		// Act
		bool matched = Regex.IsMatch(text, config.EnterExpect!, config.EnterExpectOptions, TimeSpan.FromSeconds(2));

		// Assert
		Assert.Equal(expected, matched);
	}

	/// <summary>
	/// Verifies, for each text of the table, which texts the secret question of the enable is read to: the word, any text on the line, a colon and blanks after it at the end of the text, in any letter case, and nothing else: no colon, text after the colon, a line end
	/// between the word and the colon, or a question that lies before the end.
	/// </summary>
	/// <param name="text">The text.</param>
	/// <param name="expected">Whether the text is the question.</param>
	[Theory]
	[InlineData("Password:", true)]
	[InlineData("password:", true)]
	[InlineData("PASSWORD:", true)]
	[InlineData("Password: ", true)]
	[InlineData("Password:\t ", true)]
	[InlineData("Enter password:", true)]
	[InlineData("Enable password for admin:", true)]
	[InlineData("enable\r\nPassword:", true)]
	[InlineData("Password :", true)]
	[InlineData("Password", false)]
	[InlineData("Password?", false)]
	[InlineData("Password: x", false)]
	[InlineData("Password:\r\n", false)]
	[InlineData("Password:\n", false)]
	[InlineData("Password:\r\narista1>", false)]
	[InlineData("Pass word:", false)]
	[InlineData("Passwor:", false)]
	[InlineData("password\r\n:", false)]
	[InlineData("password\n:", false)]
	[InlineData("Username:", false)]
	[InlineData("", false)]
	public void Enable_SecretQuestionOfThePlatform_IsTheWordAndAColonAtTheEndOfTheText(string text, bool expected)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(text);
		EnableSpec enable = Assert.IsAssignableFrom<EnableSpec>(PlatformOf().Enable);

		// Act
		bool matched = Regex.IsMatch(text, enable.SecretPattern, enable.SecretPatternOptions, TimeSpan.FromSeconds(2));

		// Assert
		Assert.Equal(expected, matched);
	}

	/// <summary>
	/// Verifies, for each text of the table, which lines the rejection patterns of the platform take for the answer of the device to a line of configuration: a line that starts after blanks with a percent sign, optional spaces (a tab or a line end between the sign and the phrase does not count) and one of four phrases, in the case written, and
	/// the line of a failed save that starts with the error mark; the third pattern is for the reply to the save only.
	/// </summary>
	/// <param name="text">The text of the reply.</param>
	/// <param name="line">Whether the text is a rejection of a configuration line.</param>
	/// <param name="save">Whether the text is a failure of the save.</param>
	[Theory]
	[InlineData("% Invalid input detected at '^' marker.", true, true)]
	[InlineData("%Invalid input", true, true)]
	[InlineData("%   Invalid input", true, true)]
	[InlineData("   % Invalid input", true, true)]
	[InlineData("\t% Invalid input", true, true)]
	[InlineData("% Invalid command", true, true)]
	[InlineData("% Incomplete command.", true, true)]
	[InlineData("% Incomplete", true, true)]
	[InlineData("% Ambiguous command:  \"s\"", true, true)]
	[InlineData("vlan 100\r\n% Invalid input", true, true)]
	[InlineData("vlan 100\n% Invalid input", true, true)]
	[InlineData("% Error opening nvram:/startup-config", false, true)]
	[InlineData("%Error", false, true)]
	[InlineData("  % Error: disk full", false, true)]
	[InlineData("% Incompletely", false, false)]
	[InlineData("% Ambiguous", false, false)]
	[InlineData("% invalid input", false, false)]
	[InlineData("% INVALID INPUT", false, false)]
	[InlineData("% Invalid", false, false)]
	[InlineData("x % Invalid input", false, false)]
	[InlineData("%% Invalid input", false, false)]
	[InlineData("%\tInvalid input", false, false)]
	[InlineData("%\nInvalid input", false, false)]
	[InlineData("%\tError", false, false)]
	[InlineData("%\nError", false, false)]
	[InlineData("# Invalid input", false, false)]
	[InlineData("Invalid input", false, false)]
	[InlineData("% Errors", false, false)]
	[InlineData("% error", false, false)]
	[InlineData("% Bad secret", false, false)]
	[InlineData("Copy completed successfully.", false, false)]
	[InlineData("", false, false)]
	public void ErrorPatterns_OfThePlatform_TakeTheLinesThatTheDeviceRejectsWith(string text, bool line, bool save)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(text);
		IReadOnlyList<ErrorPattern> patterns = PlatformOf().ErrorPatterns;

		// Act
		bool configLine = Regex.IsMatch(text, patterns[0].Pattern, patterns[0].Options, TimeSpan.FromSeconds(2));
		bool saveRejection = Regex.IsMatch(text, patterns[1].Pattern, patterns[1].Options, TimeSpan.FromSeconds(2));
		bool saveError = Regex.IsMatch(text, patterns[2].Pattern, patterns[2].Options, TimeSpan.FromSeconds(2));

		// Assert
		Assert.Equal(line, configLine);
		Assert.Equal(line, saveRejection);
		Assert.Equal(!line && save, saveError);
	}

	/// <summary>
	/// Verifies that the port-state profile of the platform is the profile of the vendor, with fixed literals: the status command, the eight diagnostic commands, the commands that shut a port down and bring it up, the patterns of the states (administratively down, up, down
	/// and disabled by the platform), the patterns of an interface that does not exist, the pattern that finds the name of the port in a reply, and the flags.
	/// </summary>
	[Fact]
	public void PortStateProfile_OfTheDriver_IsTheProfileOfTheVendor()
	{
		// Act
		PortStateProfile profile = ProfileOfTheDriver();

		// Assert
		Assert.Equal("show interfaces {interface}", profile.StatusCommand);
		Assert.Equal(
			[
				"show interfaces {interface}",
				"show interfaces {interface} description",
				"show interfaces {interface} counters errors",
				"show interfaces {interface} status",
				"show interfaces {interface} phy detail",
				"show interfaces {interface} transceiver detail",
				"show lldp neighbors {interface} detail",
				"show logging | include {interface}",
			],
			profile.DiagnosticCommands);
		Assert.Equal(["interface {interface}", "shutdown"], profile.ShutdownCommands);
		Assert.Equal(["interface {interface}", "no shutdown"], profile.NoShutdownCommands);
		Assert.Equal(["is administratively down"], profile.AdminDownPatterns);
		Assert.Equal(["line protocol is up"], profile.OperUpPatterns);
		Assert.Equal(["line protocol is (?:down|notpresent)"], profile.OperDownPatterns);
		Assert.Equal(["err-disabled"], profile.ErrDisabledPatterns);
		Assert.Equal(["Invalid interface", @"%\s*Invalid input detected", @"%\s*(?:Ambiguous|Incomplete) command"], profile.NotFoundPatterns);
		Assert.Empty(profile.ManagementInterfacePatterns);
		Assert.Equal(@"^(?<name>\S+) is ", profile.NamePattern);
		Assert.False(profile.RequiresExplicitAllow);
		Assert.True(profile.SupportsRemediation);
		Assert.False(profile.EmptyReplyIsNotFound);
		Assert.Empty(profile.ExceptDeviceTypes);
	}

	/// <summary>
	/// Verifies, for each text of the table, which replies the three state patterns and the name pattern of the profile take, case-sensitively as the profile says: the text of a port that is shut down by the operator, a port that is up, a port that is down or not present, a
	/// port that the platform disabled, and the first word of the header of the reply.
	/// </summary>
	/// <param name="text">The reply.</param>
	/// <param name="adminDown">Whether the reply says the port is administratively down.</param>
	/// <param name="up">Whether the reply says the line protocol is up.</param>
	/// <param name="down">Whether the reply says the line protocol is down or not present.</param>
	/// <param name="disabled">Whether the reply says the port is err-disabled.</param>
	/// <param name="name">The name that the name pattern finds, or empty when it finds none.</param>
	[Theory]
	[InlineData("Ethernet1 is administratively down, line protocol is down (disabled)", true, false, true, false, "Ethernet1")]
	[InlineData("Ethernet1 is up, line protocol is up (connected)", false, true, false, false, "Ethernet1")]
	[InlineData("Ethernet2 is down, line protocol is down (notconnect)", false, false, true, false, "Ethernet2")]
	[InlineData("Ethernet3 is down, line protocol is notpresent (notpresent)", false, false, true, false, "Ethernet3")]
	[InlineData("Ethernet4 is down, line protocol is down (errdisabled err-disabled)", false, false, true, true, "Ethernet4")]
	[InlineData("Ethernet1 is Administratively Down, Line Protocol Is Up", false, false, false, false, "Ethernet1")]
	[InlineData("Ethernet1 is up, line protocol is up\r\nEthernet2 is down", false, true, false, false, "Ethernet1")]
	[InlineData("Management1 is up, line protocol is up (connected)", false, true, false, false, "Management1")]
	[InlineData("  Ethernet1 is up", false, false, false, false, "")]
	[InlineData("Ethernet1 up", false, false, false, false, "")]
	[InlineData("", false, false, false, false, "")]
	public void PortStateProfile_Patterns_TakeTheTextOfAReplyAsTheProfileSays(string text, bool adminDown, bool up, bool down, bool disabled, string name)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(text);
		PortStateProfile profile = ProfileOfTheDriver();

		// Act
		bool adminDownMatched = Regex.IsMatch(text, profile.AdminDownPatterns[0], RegexOptions.None, TimeSpan.FromSeconds(2));
		bool upMatched = Regex.IsMatch(text, profile.OperUpPatterns[0], RegexOptions.None, TimeSpan.FromSeconds(2));
		bool downMatched = Regex.IsMatch(text, profile.OperDownPatterns[0], RegexOptions.None, TimeSpan.FromSeconds(2));
		bool disabledMatched = Regex.IsMatch(text, profile.ErrDisabledPatterns[0], RegexOptions.None, TimeSpan.FromSeconds(2));
		Match header = Regex.Match(text, profile.NamePattern!, RegexOptions.None, TimeSpan.FromSeconds(2));

		// Assert
		Assert.Equal(adminDown, adminDownMatched);
		Assert.Equal(up, upMatched);
		Assert.Equal(down, downMatched);
		Assert.Equal(disabled, disabledMatched);
		Assert.Equal(name, header.Success ? header.Groups["name"].Value : string.Empty);
	}

	/// <summary>
	/// Verifies, for each text of the table, which replies the three patterns of an interface that does not exist take: the words of the platform for an invalid interface, the invalid-input mark with its marker text, and the ambiguous and incomplete command marks.
	/// </summary>
	/// <param name="text">The reply.</param>
	/// <param name="notFound">Whether one of the patterns takes the reply.</param>
	[Theory]
	[InlineData("% Invalid interface name", true)]
	[InlineData("Invalid interface", true)]
	[InlineData("% Invalid input detected at '^' marker.", true)]
	[InlineData("%Invalid input detected", true)]
	[InlineData("%   Invalid input detected", true)]
	[InlineData("% Ambiguous command", true)]
	[InlineData("%Incomplete command", true)]
	[InlineData("%  Incomplete command", true)]
	[InlineData("% Invalid input", false)]
	[InlineData("% Ambiguous", false)]
	[InlineData("% Incomplete", false)]
	[InlineData("invalid interface", false)]
	[InlineData("% invalid input detected", false)]
	[InlineData("Ethernet1 is up", false)]
	[InlineData("", false)]
	public void PortStateProfile_NotFoundPatterns_TakeTheRepliesOfAnInterfaceThatDoesNotExist(string text, bool notFound)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(text);
		PortStateProfile profile = ProfileOfTheDriver();

		// Act
		bool matched = profile.NotFoundPatterns.Any(pattern => Regex.IsMatch(text, pattern, RegexOptions.None, TimeSpan.FromSeconds(2)));

		// Assert
		Assert.Equal(notFound, matched);
	}

	/// <summary>
	/// Verifies that the port-state profile of the platform comes with the driver: a host that added the driver reads it from the registry, without a commit and without a shared candidate, and a host that did not add the driver, or removed it again, has none.
	/// </summary>
	[Fact]
	public void PortStateProfile_OfTheDriver_IsInTheRegistryOfAHostThatAddedItAndOnlyThere()
	{
		// Act
		ResolvedPortStateProfile? added = RegistryOf(static drivers => drivers.AddAristaDriver()).GetPortStateProfile(DEVICE_TYPE);
		ResolvedPortStateProfile? never = RegistryOf(null).GetPortStateProfile(DEVICE_TYPE);
		ResolvedPortStateProfile? removed = RegistryOf(static drivers => drivers.AddAristaDriver().RemoveAristaDriver()).GetPortStateProfile(DEVICE_TYPE);

		// Assert
		Assert.NotNull(added);
		Assert.Equal("show interfaces {interface}", added.Profile.StatusCommand);
		Assert.False(added.CommitAfter);
		Assert.False(added.SharedCandidate);
		Assert.Null(never);
		Assert.Null(removed);
	}

	/// <summary>
	/// Verifies that the profile is part of the description of the platform and not an attachment of the verb: the description holds the entry under the key of the port-state profile, so a host that replaces the profile with the update verb of the profiles package finds one to
	/// replace.
	/// </summary>
	[Fact]
	public void PortStateProfile_OfTheDriver_IsAnEntryOfTheDescriptionOfThePlatform()
	{
		// Arrange
		PlatformDescriptor platform = PlatformOf();

		// Act
		bool found = platform.TryGetExtension("port-state", out PortStateProfile? profile);

		// Assert
		Assert.True(platform.Extensions.ContainsKey("port-state"));
		Assert.Single(platform.Extensions);
		Assert.True(found);
		Assert.Equal("show interfaces {interface}", profile!.StatusCommand);
	}

	/// <summary>
	/// Verifies that a host that adds a port-state profile for the platform while the driver is registered gets a start-up problem and no change, because the description of the platform already holds a profile, and that the update verb of the profiles package replaces the
	/// profile without a problem: the one finding, unfiltered, is the problem with the fixed text under the owner of the profiles package, it is the one open problem, the options of the container refuse to start with its text, and the profile read from the registry stays the one
	/// of the driver; with the update verb there is no finding and the read profile is the replacement.
	/// </summary>
	[Fact]
	public void AddPortStateProfile_ForThePlatformOfTheDriver_IsAStartupProblemAndTheUpdateVerbReplacesTheProfile()
	{
		// Arrange
		PortStateProfile held = ProfileOfTheDriver();
		PortStateProfile replacement = held with { EmptyReplyIsNotFound = true };
		ServiceCollection added = new();
		_ = added.AddNetTiller().ConfigureDrivers(drivers => drivers.AddAristaDriver().AddPortStateProfile(DEVICE_TYPE, replacement));
		ServiceCollection updated = new();
		_ = updated.AddNetTiller().ConfigureDrivers(drivers => drivers.AddAristaDriver().UpdatePortStateProfile(DEVICE_TYPE, replacement));
		using ServiceProvider addedProvider = added.BuildServiceProvider();
		using ServiceProvider updatedProvider = updated.BuildServiceProvider();
		FeatureCatalog addedCatalog = addedProvider.GetRequiredService<FeatureCatalog>();
		FeatureCatalog updatedCatalog = updatedProvider.GetRequiredService<FeatureCatalog>();

		// Act
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => addedProvider.GetRequiredService<IOptions<NetTillerOptions>>().Value);
		_ = updatedProvider.GetRequiredService<IOptions<NetTillerOptions>>().Value;

		// Assert
		FeatureFinding problem = new(FeatureSeams.PLATFORM_DATA, "extension.arista_eos.port-state", null, FeatureSeverity.Problem, HELD_TEXT, "GoldBull.NetTiller.Profiles");
		Assert.Equal([problem], addedCatalog.Findings);
		Assert.Equal([problem], addedCatalog.OpenProblems);
		Assert.Equal(["NetTiller feature problem on the seam 'platform-data' (key 'extension.arista_eos.port-state'): " + HELD_TEXT], failure.Failures);
		Assert.False(addedProvider.GetRequiredService<DeviceDriverRegistry>().GetPortStateProfile(DEVICE_TYPE)!.Profile.EmptyReplyIsNotFound);
		Assert.Empty(updatedCatalog.Findings);
		Assert.Empty(updatedCatalog.OpenProblems);
		Assert.True(updatedProvider.GetRequiredService<DeviceDriverRegistry>().GetPortStateProfile(DEVICE_TYPE)!.Profile.EmptyReplyIsNotFound);
	}

	/// <summary>
	/// Verifies that the family rules carry the family <c>eos</c>, the pattern with the inline option for letter case, and the evidence that says why the line is volatile: the three rules of the package, each with its own pattern and its own text, and the three constants
	/// that the patterns are written from.
	/// </summary>
	[Fact]
	public void Rules_OfEos_HaveTheFamilyThePatternAndTheEvidence()
	{
		// Act
		FamilyVolatileLineRule time = AristaConfigData.TimeHeaderRule;
		FamilyVolatileLineRule command = AristaConfigData.CommandHeaderRule;
		FamilyVolatileLineRule modified = AristaConfigData.StartupConfigModifiedRule;

		// Assert
		Assert.Equal("eos", time.Family.Name);
		Assert.Equal(@"(?i)^\s*!\s*Time:.*$", time.Pattern);
		Assert.Equal("EOS prints the time of the read in a header comment; it differs on every read. Pinned by repository tests; no vendor document was found.", time.Evidence);
		Assert.Equal("eos", command.Family.Name);
		Assert.Equal(@"(?i)^\s*!\s*Command:.*$", command.Pattern);
		Assert.Equal("EOS prints a header comment that repeats the command that produced the output.", command.Evidence);
		Assert.Equal("eos", modified.Family.Name);
		Assert.Equal(@"(?i)^\s*!\s*Startup-config last modified at\b.*$", modified.Pattern);
		Assert.Equal("EOS prints a comment with the time and user of the last change to the startup configuration.", modified.Evidence);
		Assert.Equal("eos", AristaConfigData.Family.Name);
		Assert.Equal("eos", AristaConfigData.FAMILY_NAME);
		Assert.Equal(@"(?i)^\s*!\s*Time:.*$", AristaConfigData.TIME_HEADER_PATTERN);
		Assert.Equal(@"(?i)^\s*!\s*Command:.*$", AristaConfigData.COMMAND_HEADER_PATTERN);
		Assert.Equal(@"(?i)^\s*!\s*Startup-config last modified at\b.*$", AristaConfigData.STARTUP_CONFIG_MODIFIED_PATTERN);
	}

	/// <summary>
	/// Verifies, for each line of the table, that the normalizer of a host that added the driver drops it or keeps it as the row says, with one ordinary line on either side that is never touched: the three rules apply to the platform of the vendor and to no other family.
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
		string normalized = NormalizerOf(static drivers => drivers.AddAristaDriver()).Normalize(input, deviceType);

		// Assert
		Assert.Equal(dropped ? "hostname r1\nend" : $"hostname r1\n{line.TrimEnd()}\nend", normalized);
	}

	/// <summary>
	/// Verifies, for each line of the table that a host with the driver drops and that is dropped for the family <c>eos</c> only, that the same decision is made by the test that asks whether a line is volatile for the device type.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	/// <param name="line">The line.</param>
	[Theory]
	[MemberData(nameof(DroppedRows))]
	public void IsVolatileLine_OnAHostWithTheDriver_IsTrueForTheDroppedLines(string deviceType, string line)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(line);

		// Act
		bool volatileLine = NormalizerOf(static drivers => drivers.AddAristaDriver()).IsVolatileLine(line, deviceType);

		// Assert
		Assert.True(volatileLine);
	}

	/// <summary>
	/// Verifies, for each line that a host with the driver drops, that the normalizer made with the public constructor does not drop it for the device type of the platform when only the three rules of the package would: that normalizer knows the built-in platforms of the
	/// core only, so it applies none of the data of a driver package, and the lines that it does drop are the ones that a built-in pattern of another family takes for a device type that no platform describes.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	/// <param name="line">The line.</param>
	[Theory]
	[MemberData(nameof(DroppedRows))]
	public void Normalize_WithThePublicConstructor_AppliesNoRuleOfThePackage(string deviceType, string line)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(line);
		string input = $"hostname r1\n{line}\nend";

		// Act
		string withTheDriver = NormalizerOf(static drivers => drivers.AddAristaDriver()).Normalize(input, deviceType);
		string publicConstructor = new ConfigNormalizer().Normalize(input, deviceType);
		string withoutTheDriver = NormalizerOf(null).Normalize(input, deviceType);

		// Assert
		Assert.Equal("hostname r1\nend", withTheDriver);
		Assert.Equal(withoutTheDriver, publicConstructor);
	}

	/// <summary>
	/// Verifies, for the lines that no built-in pattern of another family takes, that a host that did not add the driver keeps them for the device type of the platform, which then resolves to every family: the time header with a space, the command header with a space, and the
	/// startup-config line, which only the three rules of the package know.
	/// </summary>
	/// <param name="line">The line.</param>
	[Theory]
	[InlineData(TIME_HEADER)]
	[InlineData(COMMAND_HEADER)]
	[InlineData(MODIFIED_HEADER)]
	[InlineData("! TIME: Tue Jan  1 00:00:00 2030")]
	[InlineData("! Startup-config last modified at")]
	public void Normalize_OnAHostWithoutTheDriver_KeepsTheLinesOnlyTheRulesOfThePackageKnow(string line)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(line);
		string input = $"hostname r1\n{line}\nend";

		// Act
		string without = NormalizerOf(null).Normalize(input, DEVICE_TYPE);
		string with = NormalizerOf(static drivers => drivers.AddAristaDriver()).Normalize(input, DEVICE_TYPE);

		// Assert
		Assert.Equal(input, without);
		Assert.Equal("hostname r1\nend", with);
	}

	/// <summary>
	/// Verifies that a configuration text that holds the three kinds of line is normalized to the text without them on a host with the driver, for the device type of the platform, and to the text with them on a host without the driver, with the lines around them untouched.
	/// </summary>
	[Fact]
	public void Normalize_OfAConfigWithAllThreeKindsOfLine_DependsOnTheDriverOnly()
	{
		// Act
		string with = NormalizerOf(static drivers => drivers.AddAristaDriver()).Normalize(WITH_HEADERS, DEVICE_TYPE);
		string without = NormalizerOf(null).Normalize(WITH_HEADERS, DEVICE_TYPE);

		// Assert
		Assert.Equal(STABLE_LINES, with);
		Assert.Equal(WITH_HEADERS, without);
	}

	/// <summary>
	/// Verifies that an unknown device type, which applies every family, drops the header comments on a host with the driver, and that a missing device type does too.
	/// </summary>
	[Fact]
	public void Normalize_ForAnUnknownOrMissingDeviceType_OnAHostWithTheDriver_AppliesTheRulesOfEveryFamily()
	{
		// Arrange
		ConfigNormalizer normalizer = NormalizerOf(static drivers => drivers.AddAristaDriver());

		// Act
		string unknown = normalizer.Normalize(WITH_HEADERS, "unknown_device");
		string missing = normalizer.Normalize(WITH_HEADERS, null);

		// Assert
		Assert.Equal(STABLE_LINES, unknown);
		Assert.Equal(STABLE_LINES, missing);
	}

	/// <summary>
	/// Verifies that the platform is the family <c>eos</c> on a host with the driver and every family on a host without it: a line that only another family drops, here the line of a rule that a host wrote for another family, is kept for the device type of the platform while the driver is registered and dropped
	/// once it is not.
	/// </summary>
	[Fact]
	public void Normalize_OfALineOfAnotherFamily_ReachesTheDeviceTypeOfThePlatformOnlyWithoutTheDriver()
	{
		// Arrange
		FamilyVolatileLineRule otherFamilyRule = new(ConfigFamilyId.FromName("probe_rule_family"), @"^# probe \d+$", "A line of another family.");
		const string INPUT = "hostname r1\n# probe 5\nend";

		// Act
		string with = NormalizerOfHost(builder => builder
			.ConfigureDrivers(static drivers => drivers.AddAristaDriver())
			.ConfigureConfigRules(rules => rules.AddFamilyVolatileLineRule(otherFamilyRule))).Normalize(INPUT, DEVICE_TYPE);
		string without = NormalizerOfHost(builder => builder.ConfigureConfigRules(rules => rules.AddFamilyVolatileLineRule(otherFamilyRule))).Normalize(INPUT, DEVICE_TYPE);

		// Assert
		Assert.Equal(INPUT, with);
		Assert.Equal("hostname r1\nend", without);
	}

	/// <summary>
	/// Verifies that the verb that removes the driver takes the rules out with it: the normalizer of a host that added the driver and removed it again hands out the text of a host that never added it, for the device type of the platform (which no platform describes any more),
	/// for a device type that no platform describes, and for two device types of platforms of other families (one of a family of its own, one of no family), and the three kinds of line are kept.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	[Theory]
	[InlineData("arista_eos")]
	[InlineData("unknown_device")]
	[InlineData(ProbeDevices.OTHER_FAMILY)]
	[InlineData(ProbeDevices.NO_FAMILY)]
	public void Normalize_AfterTheDriverWasRemoved_GivesTheTextOfAHostThatNeverAddedIt(string deviceType)
	{
		// Arrange
		ConfigNormalizer never = NormalizerOf(null);
		ConfigNormalizer removed = NormalizerOf(static drivers => drivers.AddAristaDriver().RemoveAristaDriver());

		// Act
		string afterTheRemoval = removed.Normalize(WITH_HEADERS, deviceType);

		// Assert
		Assert.Equal(never.Normalize(WITH_HEADERS, deviceType), afterTheRemoval);
		Assert.Contains(TIME_HEADER, afterTheRemoval, StringComparison.Ordinal);
		Assert.Contains(COMMAND_HEADER, afterTheRemoval, StringComparison.Ordinal);
		Assert.Contains(MODIFIED_HEADER, afterTheRemoval, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the rules are put back when the driver is added again after it was removed: the add verb puts the rules in force on every call, so the header comments are dropped again.
	/// </summary>
	[Fact]
	public void Normalize_AfterTheDriverWasRemovedAndAddedAgain_DropsTheHeaderCommentsAgain()
	{
		// Arrange
		ConfigNormalizer again = NormalizerOf(static drivers => drivers.AddAristaDriver().RemoveAristaDriver().AddAristaDriver());

		// Act
		string normalized = again.Normalize(WITH_HEADERS, DEVICE_TYPE);

		// Assert
		Assert.Equal(STABLE_LINES, normalized);
	}

	/// <summary>
	/// Verifies that the verb that removes the driver takes out the three rules of the package and nothing else: a rule of the host for the same family, with another pattern, and the built-in patterns stay in force, while the header comments of the package come back. The
	/// removed platform resolves to every family, so the rule of the host and the built-in uptime pattern reach its device type.
	/// </summary>
	[Fact]
	public void Normalize_AfterTheDriverWasRemoved_KeepsTheRuleOfTheHostAndTheBuiltInPatterns()
	{
		// Arrange
		FamilyVolatileLineRule hostRule = new(ConfigFamilyId.FromName("eos"), @"^# custom \d+$", "A line of the host.");
		const string INPUT = "hostname r1\n# custom 5\n# uptime 12 days\n" + COMMAND_HEADER + "\nend";
		ConfigNormalizer normalizer = NormalizerOfHost(builder => builder
			.ConfigureDrivers(static drivers => drivers.AddAristaDriver())
			.ConfigureConfigRules(rules => rules.AddFamilyVolatileLineRule(hostRule))
			.ConfigureDrivers(static drivers => drivers.RemoveAristaDriver()));

		// Act
		string forTheRemovedPlatform = normalizer.Normalize(INPUT, DEVICE_TYPE);
		string forAnotherFamily = normalizer.Normalize(INPUT, ProbeDevices.OTHER_FAMILY);

		// Assert
		Assert.Equal("hostname r1\n" + COMMAND_HEADER + "\nend", forTheRemovedPlatform);
		Assert.Equal("hostname r1\n# custom 5\n" + COMMAND_HEADER + "\nend", forAnotherFamily);
	}

	/// <summary>
	/// Verifies that the rules of the package are not built-in rules: a host that added the driver and then took the built-in volatile-line rules out still drops the header comments of an EOS configuration, while the built-in rules are gone (the line that the built-in
	/// uptime pattern drops is kept, for a device type of another family as for the platform).
	/// </summary>
	[Fact]
	public void Normalize_AfterTheBuiltInRulesWereRemoved_StillDropsTheHeaderCommentsOfAnEosConfig()
	{
		// Arrange
		const string INPUT = "# uptime 12 days\n" + TIME_HEADER + "\n" + COMMAND_HEADER + "\n" + MODIFIED_HEADER + "\nhostname r1";
		ConfigNormalizer normalizer = NormalizerOfHost(static builder => builder
			.ConfigureDrivers(static drivers => drivers.AddAristaDriver())
			.ConfigureConfigRules(static rules => rules.RemoveBuiltInVolatileLineRules()));

		// Act
		string forArista = normalizer.Normalize(INPUT, DEVICE_TYPE);
		string forAnotherFamily = normalizer.Normalize(INPUT, ProbeDevices.OTHER_FAMILY);

		// Assert
		Assert.Equal("# uptime 12 days\nhostname r1", forArista);
		Assert.Equal(INPUT, forAnotherFamily);
	}

	/// <summary>
	/// Documents a limitation of the removal: the remove verb of the drivers scope takes out the driver and not the three rules of the package, so for the device type of the removed platform, which now resolves to every family, the header comments are still dropped as before
	/// the call, and the three family rules are still in force in the feature log. A host that wants the rules withdrawn with the driver calls <see cref="AristaDriverExtensions.RemoveAristaDriver"/>, which the other tests of this class cover.
	/// </summary>
	[Fact]
	public void Normalize_AfterTheCoreRemoveOfTheDriver_StillDropsTheHeaderComments_DocumentedLimitationUseRemoveAristaDriver()
	{
		// Arrange
		ConfigNormalizer present = NormalizerOf(static drivers => drivers.AddAristaDriver());
		ConfigNormalizer coreRemoved = NormalizerOf(static drivers => drivers.AddAristaDriver().Remove(HOST_OWNER, DEVICE_TYPE));
		CatalogView catalog = CatalogOf(static drivers => drivers.AddAristaDriver().Remove(HOST_OWNER, DEVICE_TYPE));

		// Act
		string afterTheCoreRemove = coreRemoved.Normalize(WITH_HEADERS, DEVICE_TYPE);

		// Assert
		Assert.Equal(present.Normalize(WITH_HEADERS, DEVICE_TYPE), afterTheCoreRemove);
		Assert.Equal(STABLE_LINES, afterTheCoreRemove);
		Assert.Equal(3, catalog.Effective.Count(IsFamilyRule));
		Assert.Null(RegistryOf(static drivers => drivers.AddAristaDriver().Remove(HOST_OWNER, DEVICE_TYPE)).GetPortStateProfile(DEVICE_TYPE));
	}

	/// <summary>
	/// Documents the same limitation for the group verb of the drivers scope: <c>RemoveGroup</c> takes the driver out by the name of its group and not the three rules of the package, so for the device type of the removed platform, which now resolves to every family, the
	/// header comments are dropped as they were before the call, and the three family rules are still in force in the feature log. <see cref="AristaDriverExtensions.RemoveAristaDriver"/> withdraws them.
	/// </summary>
	[Fact]
	public void Normalize_AfterTheCoreRemoveGroupOfTheDriver_StillDropsTheHeaderComments_DocumentedLimitationUseRemoveAristaDriver()
	{
		// Arrange
		ConfigNormalizer present = NormalizerOf(static drivers => drivers.AddAristaDriver());
		ConfigNormalizer groupRemoved = NormalizerOf(static drivers => drivers.AddAristaDriver().RemoveGroup(HOST_OWNER, "Arista"));
		CatalogView catalog = CatalogOf(static drivers => drivers.AddAristaDriver().RemoveGroup(HOST_OWNER, "Arista"));

		// Act
		string afterTheCoreRemoveGroup = groupRemoved.Normalize(WITH_HEADERS, DEVICE_TYPE);

		// Assert
		Assert.Equal(present.Normalize(WITH_HEADERS, DEVICE_TYPE), afterTheCoreRemoveGroup);
		Assert.Equal(STABLE_LINES, afterTheCoreRemoveGroup);
		Assert.Equal(3, catalog.Effective.Count(IsFamilyRule));
		Assert.Null(RegistryOf(static drivers => drivers.AddAristaDriver().RemoveGroup(HOST_OWNER, "Arista")).GetPortStateProfile(DEVICE_TYPE));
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
