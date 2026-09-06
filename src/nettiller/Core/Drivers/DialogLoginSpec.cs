// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Drivers;

/// <summary>
/// How a platform logs in with a dialog in the session: what its user-name and password prompts look like, what a refusal looks like, how each answer ends, and what the device may ask on the way.
/// </summary>
/// <remarks>
/// <para>
/// A protocol that carries no authentication of its own (Telnet is one) leaves the session to log in with a dialog after the connection is open. The engine reads whatever the device prints and answers what it recognizes: the
/// <see cref="UserNamePattern"/> with the user name, the <see cref="PasswordPattern"/> with the password, a <see cref="Questions">question</see> with its answer. It is done when the prompt of the platform
/// (or <see cref="PromptPattern"/>) appears, which also covers a device that asks for nothing. A platform without this part (<see cref="PlatformDescriptor.DialogLogin"/> is <see langword="null"/>) is reached
/// raw: nothing is read and nothing is written, as for a terminal server.
/// </para>
/// <para>
/// <b>When a prompt is answered.</b> A prompt or a question is answered only after the channel was silent for <see cref="TimingSpec.SetupSettle"/>, so that a prompt the device draws again, or one that follows in the
/// same moment, is seen first. The exception is the password prompt that follows the user name: the device waits for the password then, and it is answered at once.
/// </para>
/// <para>
/// <b>A silent device.</b> A carriage return is written only after the channel was silent for a whole read timeout, and again after each further one, so a slow device that answers within that time is never nudged. It
/// wakes a device that waits for a key, and moves on from a question that the patterns do not recognize.
/// </para>
/// <para>
/// <b>Safety rules.</b> The password is typed at most once: a prompt for the credentials that comes back after it was typed, and a <see cref="RefusalPatterns">refusal</see>, end the login with a
/// <see cref="DeviceAuthenticationException"/> and never a second attempt, because a repeated wrong password can lock the account. A prompt counts only at the end of the text, where a device waits for
/// input, so a banner that mentions the word is not answered, and the echo of the user name is never taken for a prompt.
/// Every pattern is evaluated without regard to case. The messages of the exceptions are fixed text: they never carry what the device printed or any credential.
/// </para>
/// </remarks>
public sealed record DialogLoginSpec
{
	/// <summary>The default expression for the user-name prompt: the word, then anything up to a colon, and the end of the text.</summary>
	internal const string DEFAULT_USER_NAME_PATTERN = @"(?:user[ \t]?name|user|(?<!last[ \t])login)[^\r\n:]{0,40}:[ \t]*\z";

	/// <summary>The default expression for the password prompt: the word, then anything up to a colon, and the end of the text.</summary>
	internal const string DEFAULT_PASSWORD_PATTERN = @"(?:password|passcode)[^\r\n:]{0,40}:[ \t]*\z";

	/// <summary>Gets the regular expression that recognizes the prompt for the user name.</summary>
	/// <value>
	/// A .NET regular expression, evaluated without regard to case, that does not match the empty string and is anchored to the end of the text (<c>$</c>, <c>\z</c> or <c>\Z</c>): only text that ends in the prompt can be waiting
	/// for the answer. The default matches <c>Username:</c>, <c>User Name:</c>, <c>User:</c> and <c>login:</c>, behind anything that stands in front of the word on the line, and leaves the <c>Last login:</c> line of a banner alone.
	/// </value>
	public string UserNamePattern { get; init; } = DEFAULT_USER_NAME_PATTERN;

	/// <summary>Gets the regular expression that recognizes the prompt for the password.</summary>
	/// <value>A .NET regular expression under the rules of <see cref="UserNamePattern"/>. The default matches <c>Password:</c> and <c>Passcode:</c>, behind anything that stands in front of the word on the line.</value>
	public string PasswordPattern { get; init; } = DEFAULT_PASSWORD_PATTERN;

	/// <summary>Gets the regular expression that recognizes the end of the login: the first prompt of the device.</summary>
	/// <value>
	/// A .NET regular expression, evaluated without regard to case, that does not match the empty string and is anchored to the end of the text, or <see langword="null"/> (the default) for the prompt of the
	/// platform (<see cref="PromptSpec"/>). A platform whose login can land in more than one kind of place (the CLI or a shell) names the prompts of all of them here.
	/// </value>
	public string? PromptPattern { get; init; }

	/// <summary>Gets the regular expressions that recognize a refusal of the credentials.</summary>
	/// <value>
	/// A list of .NET regular expressions, evaluated without regard to case, none of which matches the empty string. The default list holds <c>Login incorrect</c>, <c>Login invalid</c>, <c>Authentication failed</c>,
	/// <c>Access denied</c> and <c>Bad passwords</c>. The patterns are looked for only after the login has typed the user name or the password, so a banner that mentions one of the phrases is not taken for a refusal. The list is copied when
	/// it is assigned.
	/// </value>
	public IReadOnlyList<string> RefusalPatterns { get; init => field = DescriptorChecks.Copy(value); } =
	[
		@"login[ \t]+(?:incorrect|invalid|failed)",
		@"authentication[ \t]+(?:failed|failure|fail)",
		@"access[ \t]+denied",
		@"bad[ \t]+(?:passwords|secrets)",
	];

	/// <summary>Gets the regular expression that recognizes the message of a device that has no password configured for the login.</summary>
	/// <value>
	/// A .NET regular expression, evaluated without regard to case, that does not match the empty string, or <see langword="null"/> (the default) to look for no such message. It is looked for during the whole
	/// login. The wording is that of a device family, so a platform that has one names it.
	/// </value>
	public string? NoPasswordPattern { get; init; }

	/// <summary>Gets what ends the line that carries the user name.</summary>
	/// <value>
	/// A non-empty sequence of carriage returns and line feeds, or <see langword="null"/> for the Enter key of the platform. A lone carriage return (the default) is what most devices accept: the line feed of a
	/// carriage return and line feed pair would arrive as a key of its own, in the middle of the next prompt.
	/// </value>
	public string? UserNameTerminator { get; init; } = "\r";

	/// <summary>Gets what ends the line that carries the password.</summary>
	/// <value>Under the rules of <see cref="UserNameTerminator"/>; a lone carriage return by default. A device that accepts only that for the password says so by keeping the default while its user name takes the Enter key.</value>
	public string? PasswordTerminator { get; init; } = "\r";

	/// <summary>Gets the questions the device may ask during the login, besides the prompts for the credentials.</summary>
	/// <value>
	/// A list of questions, each answered at most once; empty by default. The questions of <see cref="PromptSpec.StartupQuestions"/> are answered during the login too, so a platform lists a question once. The answer is
	/// typed with the Enter key of the platform. The list is copied when it is assigned.
	/// </value>
	public IReadOnlyList<StartupQuestion> Questions { get; init => field = DescriptorChecks.Copy(value); } = [];

	/// <summary>Adds every problem with this part of the descriptor to a list.</summary>
	/// <param name="path">The path of this part.</param>
	/// <param name="violations">The list.</param>
	internal void Validate(string path, List<PlatformViolation> violations)
	{
		ValidateAnchored(violations, $"{path}.{nameof(UserNamePattern)}", UserNamePattern);
		ValidateAnchored(violations, $"{path}.{nameof(PasswordPattern)}", PasswordPattern);
		if (PromptPattern is not null)
		{
			ValidateAnchored(violations, $"{path}.{nameof(PromptPattern)}", PromptPattern);
		}

		for (int index = 0; index < RefusalPatterns.Count; index++)
		{
			DescriptorChecks.Pattern(violations, $"{path}.{nameof(RefusalPatterns)}[{index}]", RefusalPatterns[index], RegexOptions.IgnoreCase);
		}

		DescriptorChecks.Pattern(violations, $"{path}.{nameof(NoPasswordPattern)}", NoPasswordPattern, RegexOptions.IgnoreCase, required: false);
		ValidateTerminator(violations, $"{path}.{nameof(UserNameTerminator)}", UserNameTerminator);
		ValidateTerminator(violations, $"{path}.{nameof(PasswordTerminator)}", PasswordTerminator);

		DescriptorChecks.ValidateEach(violations, $"{path}.{nameof(Questions)}", Questions, "A question must not be null.", static (question, itemPath, found) => question.Validate(itemPath, found));
	}

	private static void ValidateAnchored(List<PlatformViolation> violations, string path, string pattern)
	{
		int before = violations.Count;
		DescriptorChecks.Pattern(violations, path, pattern, RegexOptions.IgnoreCase);
		if (violations.Count == before && !Engine.PatternCheck.IsEndAnchored(pattern))
		{
			DescriptorChecks.Add(violations, path, "The expression must be anchored to the end of the text ($, \\z or \\Z): only text that ends in the prompt is waiting for an answer.");
		}
	}

	private static void ValidateTerminator(List<PlatformViolation> violations, string path, string? terminator)
	{
		if (terminator is not null && (terminator.Length == 0 || terminator.Any(static character => character is not ('\r' or '\n'))))
		{
			DescriptorChecks.Add(violations, path, "A line end is one or more carriage returns and line feeds.");
		}
	}
}
