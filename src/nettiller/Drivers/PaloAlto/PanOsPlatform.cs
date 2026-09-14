// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.PaloAlto;

/// <summary>
/// The description of Palo Alto Networks PAN-OS as a platform (<c>paloalto_panos</c>).
/// </summary>
/// <remarks>
/// <para>
/// <b>Prompts.</b> The prompt is <c>user@host&gt; </c> in operational mode and <c>user@host# </c> in configuration mode, with a line <c>[edit]</c> above the configuration prompt ("Change CLI Modes" of Palo Alto
/// Networks). The prompt pattern asks for the <c>user@host</c> form and takes the <c>[edit]</c> line, with any text inside its brackets, as part of the prompt, so the reply to a command ends above it. An <c>[edit]</c> line in lower
/// case that is the last line of an output is taken off as well, and one higher up stays; a line in braces is ordinary output here. With scripting mode on the device prints each prompt once, so no line inside an output is taken off.
/// </para>
/// <para>
/// <b>Session setup.</b> Three commands change the CLI of the session, in this order: scripting mode is switched on first (while it is on, the Tab key does not complete and <c>?</c> prints no help), then the pager is switched
/// off, and the terminal width is set to 500 columns last ("Customize the CLI" of Palo Alto Networks, and the knowledge-base article <c>kA10g000000Cm1fCAC</c> for the pager).
/// The order is chosen so that scripting mode is already on when the other two commands are written, and the pager is already off when the width is set; it is a choice of this product, not a requirement that has been
/// checked against a device. A width of 500 is what the knowledge-base article
/// <c>kA10g000000Cm7PCAS</c> prescribes, with a height of 500, for a console whose output overwrites itself; that article does not say which widths the device accepts. The next command is written once the reply to the previous one
/// has ended at the prompt, and an error text from the device ends there as well, so a refused setting does not stop the open. The echo of the command has to arrive before that, though: a command that is not echoed fails the
/// open on the read timeout of the preparation. The base prompt is found after the last reply.
/// </para>
/// <para>
/// <b>Starting up.</b> A firewall that is still starting can accept the login and then print that it cannot reach its management server, or that the management server forced the session to time out, and close the
/// session without a prompt. The open then fails with a retriable failure (<see cref="PromptSpec.StartingUpPattern"/>). No command is sent to ask whether the firewall is ready: a prompt is the sign of it. These texts were
/// recorded on a PAN-OS 12.1.4 virtual firewall.
/// </para>
/// <para>
/// <b>The candidate is shared.</b> Lines typed after <c>configure</c> stay in one candidate that every administrator sees and that outlives the session (<see cref="CandidateLifetime.Shared"/>). <c>run show config diff</c> prints nothing
/// when the candidate holds no change and <c>revert config</c> discards the lines; the replies to the two commands come from the scripted transcript of the platform and have not been checked against a device. A rejected line leaves
/// the lines before it in the candidate. <c>exit</c> leaves the configuration mode and prints <c>Exiting configuration mode</c>.
/// </para>
/// <para>
/// <b>Commit.</b> A commit is a job of the device: its reply is a line that announces the job, progress text with percentages, and then the result, followed by the configuration prompt. A commit is a success only when the text after
/// the echo of the commit line holds <c>Configuration committed successfully</c>, in any letter case and with single blanks ("Commit Configuration Changes" of Palo Alto Networks); a job that fails prints other text, so a reply
/// without the marker is a rejected configuration whose exception carries the device output. The configuration mode is left as part of the commit. The comment is quoted, so the quote and the backslash are refused in it together with
/// the control characters. The platform has no save command: a commit makes the configuration active.
/// </para>
/// <para>
/// <b>Detection.</b> One fingerprint, which belongs to the description and so exists only while the driver is registered: the <c>model:</c> row of the reply to <c>show system info</c>, with a model name that starts with <c>PA</c>, in any
/// letter case (<see cref="Fingerprints"/>).
/// </para>
/// <para>
/// <b>Config family.</b> The platform names its own family (<see cref="Family"/>); the family has no volatile-line pattern of its own, so a device of the platform applies only the patterns that every platform shares.
/// </para>
/// <para>
/// <b>Error patterns.</b> A rejected command prints <c>Invalid syntax.</c> or <c>Unknown command: ...</c> at the start of a line. They come from the scripted transcript of the platform, not from a capture of a device
/// (<see cref="PatternOrigin.Transcript"/>).
/// </para>
/// </remarks>
internal static class PanOsPlatform
{
	/// <summary>The word every commit line starts with.</summary>
	internal const string COMMIT_COMMAND = "commit";

	/// <summary>The word that introduces the comment of a commit.</summary>
	internal const string DESCRIPTION_WORD = "description";

	/// <summary>The word that makes a commit a forced commit.</summary>
	internal const string FORCE_WORD = "force";

	/// <summary>The word that makes a commit a partial commit.</summary>
	internal const string PARTIAL_WORD = "partial";

	/// <summary>The word that names the device and network scope of a partial commit.</summary>
	internal const string DEVICE_AND_NETWORK_WORD = "device-and-network";

	/// <summary>The word that names the policy and objects scope of a partial commit.</summary>
	internal const string POLICY_AND_OBJECTS_WORD = "policy-and-objects";

	/// <summary>The word that names the option for no virtual system of a partial commit.</summary>
	internal const string NO_VSYS_WORD = "no-vsys";

	/// <summary>The word that follows a scope a partial commit leaves out.</summary>
	internal const string CLOSING_WORD = "excluded";

	/// <summary>The prompt at the end of the text: the <c>user@host</c> form on a line of its own, then a <c>#</c> or a <c>&gt;</c>, with the <c>[edit]</c> line above it when there is one.</summary>
	internal const string PROMPT_PATTERN = @"(?:^\[edit[^\]\r\n]*\][ \t\r]*\n)?^[^\s@]+@[^\r\n]*[#>][ \t]*\z";

	/// <summary>A line that belongs to the prompt below it: <c>[edit]</c>, with or without a place inside the brackets, in the lower case the device prints.</summary>
	internal const string CONTEXT_LINE_PATTERN = @"^\[edit[^\]\r\n]*\][ \t\r]*$";

	/// <summary>The two lines, at the start of a line, of a firewall that is still starting and cannot reach its management server.</summary>
	internal const string STARTING_UP_PATTERN = @"^[ \t]*(?:Cannot connect to management server|Forced session timeout from management server)";

	/// <summary>The text of a successful commit job, in any letter case.</summary>
	internal const string COMMIT_SUCCESS_PATTERN = "(?i:Configuration committed successfully)";

	/// <summary>The rejections at the start of a line: an invalid command line and an unknown command.</summary>
	internal const string REJECTION_PATTERN = @"^[ \t]*(?:Invalid syntax|Unknown command)\b";

	/// <summary>The name of the config family of the platform.</summary>
	internal const string FAMILY_NAME = "panos";

	/// <summary>Gets the config family of the platform.</summary>
	/// <value>The family named <see cref="FAMILY_NAME"/>. The family has no volatile-line pattern of its own: a device of the platform applies only the patterns every platform shares.</value>
	internal static ConfigFamilyId Family { get; } = ConfigFamilyId.FromName(FAMILY_NAME);

	/// <summary>Gets the fingerprints of PAN-OS.</summary>
	/// <value>One signature: the <c>model:</c> row of the system information, separated by at least one blank or tab from a model name that starts with <c>PA</c>.</value>
	/// <remarks>The model name of the management appliance (<c>Panorama</c>) starts with those letters, so it matches; the model names of the M-series appliances do not.</remarks>
	internal static IReadOnlyList<DetectionSignature> Fingerprints { get; } =
	[
		new DetectionSignature
		{
			Command = "show system info",
			Pattern = @"model:[ \t]+PA",
			Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
			Priority = DetectionSignature.SPECIFIC_PRIORITY,
		},
	];

	/// <summary>Gets the description of the platform.</summary>
	/// <value>An immutable descriptor that validates clean, with the port-state profile of the platform attached.</value>
	internal static PlatformDescriptor Descriptor { get; } = new PlatformDescriptor
	{
		Name = "paloalto_panos",
		ConfigFamily = Family,
		AcceptedLogins = [TransportLoginStyle.TransportAuthenticated, TransportLoginStyle.InBandDialog],
		DialogLogin = new DialogLoginSpec(),
		TemplatePlatform = "paloalto_panos",
		Terminal = new TerminalSpec { RemovesEscapeSequences = true },
		Prompt = new PromptSpec
		{
			Terminators = ["#", ">"],
			Pattern = PROMPT_PATTERN,
			PatternOptions = RegexOptions.Multiline,
			BasePromptAfterSetup = true,
			ContextLinePattern = CONTEXT_LINE_PATTERN,
			StartingUpPattern = STARTING_UP_PATTERN,
			StartingUpPatternOptions = RegexOptions.Multiline,
			Modes = [new ModeRule { Mode = PlatformMode.Config, Pattern = @"#[ \t]*\z" }],
		},
		Setup =
		[
			new SetupStep { Command = "set cli scripting-mode on" },
			new SetupStep { Command = "set cli pager off", Role = SetupStepRole.Paging },
			new SetupStep { Command = "set cli terminal width 500", Role = SetupStepRole.Width },
		],
		Retrieval = new ConfigRetrievalSpec { RunningCommand = "show config running" },
		Config = new ConfigSpec
		{
			EnterCommand = "configure",
			ExitCommand = "exit",
		},
		ErrorPatterns =
		[
			new ErrorPattern
			{
				Pattern = REJECTION_PATTERN,
				Options = RegexOptions.Multiline,
				Origin = PatternOrigin.Transcript,
				Source = "PanosScript transcript: an unknown command in operational mode, and an invalid-syntax reply to a configuration line",
			},
		],
		Commit = new CommitSpec
		{
			Model = CommitModel.Candidate,
			Lifetime = CandidateLifetime.Shared,
			AutomaticRollback = true,
			DiscardCommand = "revert config",
			CandidateDiffCommand = "run show config diff",
			Command = COMMIT_COMMAND,
			Features = CommitFeatures.Comment,
			CommentTemplate = COMMIT_COMMAND + " " + DESCRIPTION_WORD + " \"" + CommitSpec.COMMENT_TOKEN + "\"",
			CommentRejectedCharacters = "\"\\",
			SuccessPatterns = [COMMIT_SUCCESS_PATTERN],
			LeavesModeAfterCommit = true,
		},
		Detection = Fingerprints,
	}.WithExtension(PanOsPortStateProfile.Value);
}
