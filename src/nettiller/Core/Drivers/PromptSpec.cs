// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Drivers;

/// <summary>
/// How a platform's prompt looks and what it says about the mode of the session.
/// </summary>
/// <remarks>
/// <para>
/// The engine finds a prompt by its <see cref="Terminators"/>: the prompt ends at the first terminator that is followed by white space or by the end of the text. A platform whose prompt
/// cannot be told that way (a prompt of two lines, a banner that contains a terminator) sets <see cref="Pattern"/>, which the engine uses instead. The mode is read from the prompt with
/// <see cref="Modes"/>: the first rule that matches wins.
/// </para>
/// <para>
/// The <b>base prompt</b> is the part of the first prompt that stays the same in every mode: the prompt without its terminator, shortened to <see cref="BasePromptMaxLength"/> where the
/// platform abbreviates the prompt in configuration mode. A platform that changes the prompt when the privilege changes (<c>sudo -s</c> turns <c>user@host:~$</c> into <c>root@host:/#</c>)
/// sets <see cref="RebaseOnModeChange"/> so that the engine finds the base prompt again after every mode change.
/// </para>
/// </remarks>
public sealed record PromptSpec
{
	/// <summary>Gets the characters a prompt ends with, the primary one first.</summary>
	/// <value>A list of non-empty strings without white space; <c>#</c> and <c>&gt;</c> by default. The list is copied when it is assigned.</value>
	public IReadOnlyList<string> Terminators { get; init => field = DescriptorChecks.Copy(value); } = ["#", ">"];

	/// <summary>Gets a regular expression that recognizes a complete prompt at the end of the text.</summary>
	/// <value>
	/// A .NET regular expression that does not match the empty string, or <see langword="null"/> (the default) to derive the prompt from <see cref="Terminators"/>. A pattern that matches a prompt of more
	/// than one line, starting at the start of a line (a context line above the prompt line), makes the engine cut the whole prompt off an output; <see cref="ContextLinePattern"/> is for a context line
	/// that this pattern does not include.
	/// </value>
	public string? Pattern { get; init; }

	/// <summary>Gets the options <see cref="Pattern"/> is evaluated with.</summary>
	/// <value><see cref="RegexOptions.None"/> by default.</value>
	public RegexOptions PatternOptions { get; init; } = RegexOptions.None;

	/// <summary>Gets the length the base prompt is shortened to.</summary>
	/// <value>A positive count, or <see langword="null"/> (the default) for no shortening. IOS abbreviates the prompt in configuration mode, and its driver uses 20.</value>
	public int? BasePromptMaxLength { get; init; }

	/// <summary>Gets a regular expression for the part of the base prompt that is dropped from its end.</summary>
	/// <value>
	/// A .NET regular expression that does not match the empty string, or <see langword="null"/> (the default) to keep the base prompt as it is. It is applied to the prompt after its terminator and
	/// <see cref="BasePromptMaxLength"/> were taken off, and only a match that ends the text is dropped. VyOS shows <c>admin@n1:~$</c> in operational mode and <c>admin@n1#</c> in configuration mode, so its driver drops the working
	/// directory and <c>admin@n1</c> is the base prompt of both.
	/// </value>
	public string? BasePromptStrip { get; init; }

	/// <summary>Gets the options <see cref="BasePromptStrip"/> is evaluated with.</summary>
	/// <value><see cref="RegexOptions.None"/> by default.</value>
	public RegexOptions BasePromptStripOptions { get; init; } = RegexOptions.None;

	/// <summary>Gets a regular expression for the decoration a prompt line carries in front of the base prompt.</summary>
	/// <value>
	/// A .NET regular expression that does not match the empty string, or <see langword="null"/> (the default) when a prompt line starts with the base prompt. It is dropped from the start of the base prompt
	/// when the engine finds it, and the engine allows it in front of the base prompt where it recognizes a prompt line by the base prompt. Huawei VRP shows <c>&lt;name&gt;</c> in user view and <c>[name]</c>,
	/// <c>[~name]</c> or <c>[*name]</c> in system view, with <c>HRP_M</c> or <c>HRP_S</c> in front on a firewall pair, so <c>(?:HRP_[MS])?[&lt;\[][~*]?</c> makes <c>name</c> the base prompt of every view.
	/// </value>
	public string? BasePromptLead { get; init; }

	/// <summary>Gets whether the engine takes the mode from the prompt that ends the reply to a mode command, instead of writing an Enter to read the prompt again.</summary>
	/// <value>
	/// <see langword="false"/> by default: after a command that enters or leaves a mode, and after a discard, the engine sends Enter and reads the prompt, so the mode it acts on is the one the device shows now.
	/// A platform whose prompt is drawn whole and settles in the reply (SR Linux prints the context line and the prompt line together, with the mode and the flag of uncommitted lines in the first)
	/// sets it, and the engine trusts the prompt that ended the read of the reply, when that prompt had a mode-check window to be drawn again or the platform marks uncommitted lines in it (<see cref="CommitSpec.DirtyPattern"/>). The prompt pattern must then match the whole prompt, or the mode would be read from half of it.
	/// </value>
	public bool TrustsReplyPrompt { get; init; }

	/// <summary>Gets whether the base prompt is found after the setup steps instead of before them.</summary>
	/// <value>
	/// <see langword="false"/> by default: the session finds the base prompt with a second Enter right after the first prompt, then runs the setup steps. A platform whose setup changes how the prompt is drawn
	/// (a step that switches the CLI engine, or one that turns a banner off) sets it, so the base prompt is read from the prompt the setup leaves behind and the session writes one Enter, after the last step.
	/// </value>
	public bool BasePromptAfterSetup { get; init; }

	/// <summary>Gets whether the base prompt is found again after every change of mode.</summary>
	/// <value><see langword="false"/> by default.</value>
	public bool RebaseOnModeChange { get; init; }

	/// <summary>Gets a regular expression that recognizes a command that changes the prompt of the device: one that moves the session into another context, or one that changes the name the prompt shows.</summary>
	/// <value>
	/// A .NET regular expression matched against the command line, or <see langword="null"/> (the default) when the platform has no such command. A firewall with several security contexts draws the name of the
	/// context in its prompt, so the command changes the prompt the engine looks for; a router that shows its identity in the prompt (MikroTik RouterOS) changes it with the command that sets the identity.
	/// </value>
	/// <remarks>
	/// A command that matches is sent without the Enter that learns the current prompt (that prompt is about to change), and its reply ends at any prompt of the platform unless the caller names an expect
	/// pattern. The engine then finds the base prompt again, so that the commands that follow end at the prompt of the new context. A configuration line that matches is read the same way.
	/// </remarks>
	public string? ContextSwitchPattern { get; init; }

	/// <summary>Gets the options <see cref="ContextSwitchPattern"/> is evaluated with.</summary>
	/// <value><see cref="RegexOptions.None"/> by default.</value>
	public RegexOptions ContextSwitchPatternOptions { get; init; } = RegexOptions.None;

	/// <summary>Gets a regular expression that recognizes the question a device asks on the line of a command and waits at: for the value of a missing argument, or for a confirmation (<see cref="ArgumentQuestionAsksConfirmation"/>).</summary>
	/// <value>
	/// A .NET regular expression matched against the end of the text a command printed, or <see langword="null"/> (the default) when the platform asks no such question. MikroTik RouterOS prints the name of the
	/// argument and a colon (<c>interface: </c>) and shows no command prompt until the value is typed, so the next line that is written is taken as the value.
	/// </value>
	/// <remarks>
	/// <para>
	/// A reply that ends at the question is not complete: the session writes the interrupt sequence of the terminal (<see cref="TerminalSpec.InterruptSequence"/>), reads the reply that ends at the prompt, and reports the command as failed.
	/// It writes no other line while the question is open. The question is told from the start of a line of the output (a field name followed by its value) by a quiet period: the match only counts when nothing more arrives
	/// within a short time. A command for which the caller names an expect pattern is not watched for the question.
	/// </para>
	/// </remarks>
	public string? ArgumentQuestionPattern { get; init; }

	/// <summary>Gets the options <see cref="ArgumentQuestionPattern"/> is evaluated with.</summary>
	/// <value><see cref="RegexOptions.None"/> by default.</value>
	public RegexOptions ArgumentQuestionPatternOptions { get; init; } = RegexOptions.None;

	/// <summary>Gets whether the question of <see cref="ArgumentQuestionPattern"/> asks to confirm something (a password, a <c>y</c> or <c>n</c>) and not for the value of a missing argument.</summary>
	/// <value><see langword="false"/> by default: the question asks for a missing argument, so the command applied nothing.</value>
	/// <remarks>
	/// A device that asks for a confirmation may already have acted on what it received. When this is <see langword="true"/>, the failure of a command quotes the question and reports
	/// <see cref="DeviceStateImpact.Unknown"/>, and says neither that an argument was missing nor that nothing was applied. A time-out because the interrupt did not bring the prompt back quotes the question too.
	/// </remarks>
	public bool ArgumentQuestionAsksConfirmation { get; init; }

	/// <summary>Gets a regular expression that recognizes the prompt of a pager: the device stopped its output and waits for a key.</summary>
	/// <value>
	/// A .NET regular expression matched against the end of the text a command printed, or <see langword="null"/> (the default) when the platform pages in no way the session has to answer. RouterOS prints
	/// <c>-- [Q quit|D dump|right]</c> after a screenful when the terminal handling is the default one.
	/// </value>
	/// <remarks>
	/// <para>
	/// A reply that ends at the pager prompt is incomplete: the session writes <see cref="PagerQuitKey"/> (the key alone, no Enter), reads the reply that ends at the prompt, and reports the command as failed, because
	/// the output it would have returned stops at a screenful. The key is written only after the prompt of the pager was seen, since a key typed at the command prompt lands on the command line. A command for which the caller
	/// names an expect pattern is not watched for the pager.
	/// </para>
	/// </remarks>
	public string? PagerPattern { get; init; }

	/// <summary>Gets the options <see cref="PagerPattern"/> is evaluated with.</summary>
	/// <value><see cref="RegexOptions.None"/> by default.</value>
	public RegexOptions PagerPatternOptions { get; init; } = RegexOptions.None;

	/// <summary>Gets the key that leaves the pager.</summary>
	/// <value>A non-empty string of printable characters without a line break; <c>q</c> by default. It is written as it is, with no Enter.</value>
	public string PagerQuitKey { get; init; } = "q";

	/// <summary>Gets the questions the device may ask before it shows its first prompt.</summary>
	/// <value>
	/// A list of questions, each answered at most once while the session is prepared; empty by default. A question that the device asks later, or that the text before the prompt only quotes, is not
	/// answered. The list is copied when it is assigned.
	/// </value>
	public IReadOnlyList<StartupQuestion> StartupQuestions { get; init => field = DescriptorChecks.Copy(value); } = [];

	/// <summary>Gets a regular expression for a text with which a device that is still starting answers a login instead of showing its first prompt.</summary>
	/// <value>
	/// A .NET regular expression that does not match the empty string, or <see langword="null"/> (the default) when the platform prints no such text. It is watched for only while the session waits for the first
	/// prompt: after the login of the protocol, or after a credential was typed in a login dialog. A match fails the open with a retriable <see cref="DeviceConnectionException"/> that says the device is still starting.
	/// </value>
	public string? StartingUpPattern { get; init; }

	/// <summary>Gets the options <see cref="StartingUpPattern"/> is evaluated with.</summary>
	/// <value><see cref="RegexOptions.None"/> by default.</value>
	public RegexOptions StartingUpPatternOptions { get; init; } = RegexOptions.None;

	/// <summary>Gets whether the device prints a blank line above the prompt that belongs to the prompt and not to the output before it.</summary>
	/// <value><see langword="false"/> by default.</value>
	public bool BlankLineBeforePrompt { get; init; }

	/// <summary>Gets the rules that map a prompt to a mode, in the order they are tried.</summary>
	/// <value>A list of rules; empty by default, which makes every prompt <see cref="PlatformMode.User"/>. The list is copied when it is assigned.</value>
	public IReadOnlyList<ModeRule> Modes { get; init => field = DescriptorChecks.Copy(value); } = [];

	/// <summary>Gets a regular expression for a line the device prints above its prompt that belongs to the prompt and not to the output before it, where <see cref="Pattern"/> does not include it.</summary>
	/// <value>
	/// A .NET regular expression that does not match the empty string, or <see langword="null"/> (the default) when the platform prints none. It is evaluated against the last line of an output once the
	/// prompt line was taken off, and a line that matches is taken off too. When <see cref="Pattern"/> matches the context line as part of a prompt of several lines, the engine cuts that whole prompt and
	/// this pattern does not apply, so one line is never cut twice. It covers a context line that <see cref="Pattern"/> leaves out (a prompt that is recognized by its last line alone) and a context line
	/// that ends a text with no prompt after it. Junos prints <c>[edit]</c> in configuration mode and <c>{master:0}</c> on a chassis above the prompt line.
	/// </value>
	public string? ContextLinePattern { get; init; }

	/// <summary>Gets the options <see cref="ContextLinePattern"/> is evaluated with.</summary>
	/// <value><see cref="RegexOptions.None"/> by default.</value>
	public RegexOptions ContextLinePatternOptions { get; init; } = RegexOptions.None;

	/// <summary>Gets whether every line of an output that begins with the prompt of the device is taken off, not only the last one.</summary>
	/// <value>
	/// <see langword="false"/> by default. The prompt is the whole of it, the name, the mode part and a terminator, so a line that only mentions the name of the device stays. MikroTik RouterOS can redraw its prompt
	/// inside an output, so its driver takes every such line off.
	/// </value>
	public bool StripsEveryPromptLine { get; init; }

	/// <summary>Gets the pattern of one log message that the device prints into a session on its own, without the line end.</summary>
	/// <value>
	/// <see langword="null"/> (the default) for a device that prints none. Otherwise a .NET regular expression without <c>^</c> and <c>$</c> that matches a whole message and nothing a command prints in place of its
	/// echo or its prompt. The engine composes it into its own expressions: a prompt ends a read also when nothing but such messages follows it, and the echo of a line counts also with such messages inside it.
	/// </value>
	/// <remarks>
	/// A console session of Cisco IOS is the case: its messages arrive after the prompt the device just drew and inside the echo of a command. Nothing is removed from the output of a command. A platform that names
	/// <see cref="Pattern"/> writes the end of that expression itself.
	/// </remarks>
	public string? LogMessagePattern { get; init; }

	/// <summary>Adds every problem with this part of the descriptor to a list.</summary>
	/// <param name="path">The path of this part.</param>
	/// <param name="violations">The list.</param>
	internal void Validate(string path, List<PlatformViolation> violations)
	{
		HashSet<string> seen = new(StringComparer.Ordinal);
		for (int index = 0; index < Terminators.Count; index++)
		{
			string? terminator = Terminators[index];
			if (string.IsNullOrEmpty(terminator) || terminator.Any(char.IsWhiteSpace))
			{
				DescriptorChecks.Add(violations, $"{path}.{nameof(Terminators)}[{index}]", "A terminator must be a non-empty string without white space.");
			}
			else if (!seen.Add(terminator))
			{
				DescriptorChecks.Add(violations, $"{path}.{nameof(Terminators)}[{index}]", "A terminator must not be listed twice.");
			}
		}

		if (Pattern is null && Terminators.Count == 0)
		{
			DescriptorChecks.Add(violations, path, "A prompt needs terminators or a pattern.");
		}

		DescriptorChecks.Pattern(violations, $"{path}.{nameof(Pattern)}", Pattern, PatternOptions, required: false);

		if (BasePromptMaxLength is { } maxLength && maxLength < 1)
		{
			DescriptorChecks.Add(violations, $"{path}.{nameof(BasePromptMaxLength)}", "The length must be positive.");
		}

		DescriptorChecks.Pattern(violations, $"{path}.{nameof(BasePromptStrip)}", BasePromptStrip, BasePromptStripOptions, required: false);
		DescriptorChecks.Pattern(violations, $"{path}.{nameof(BasePromptLead)}", BasePromptLead, RegexOptions.None, required: false);

		DescriptorChecks.ValidateEach(violations, $"{path}.{nameof(Modes)}", Modes, "A rule must not be null.", static (rule, itemPath, found) => rule.Validate(itemPath, found));

		DescriptorChecks.Pattern(violations, $"{path}.{nameof(ContextLinePattern)}", ContextLinePattern, ContextLinePatternOptions, required: false);
		DescriptorChecks.Pattern(violations, $"{path}.{nameof(ContextSwitchPattern)}", ContextSwitchPattern, ContextSwitchPatternOptions, required: false);
		DescriptorChecks.Pattern(violations, $"{path}.{nameof(ArgumentQuestionPattern)}", ArgumentQuestionPattern, ArgumentQuestionPatternOptions, required: false);
		DescriptorChecks.Pattern(violations, $"{path}.{nameof(PagerPattern)}", PagerPattern, PagerPatternOptions, required: false);
		DescriptorChecks.Pattern(violations, $"{path}.{nameof(LogMessagePattern)}", LogMessagePattern, RegexOptions.None, required: false);

		if (string.IsNullOrEmpty(PagerQuitKey) || DescriptorChecks.HasControlCharacter(PagerQuitKey))
		{
			DescriptorChecks.Add(violations, $"{path}.{nameof(PagerQuitKey)}", "The key that leaves the pager must be non-empty printable text without a line break.");
		}

		DescriptorChecks.Pattern(violations, $"{path}.{nameof(StartingUpPattern)}", StartingUpPattern, StartingUpPatternOptions, required: false);
		DescriptorChecks.ValidateEach(violations, $"{path}.{nameof(StartupQuestions)}", StartupQuestions, "A question must not be null.", static (question, itemPath, found) => question.Validate(itemPath, found));
	}
}
