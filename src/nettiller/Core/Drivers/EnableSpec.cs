// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Drivers;

/// <summary>
/// How a session moves from the unprivileged mode to the privileged mode, and back.
/// </summary>
/// <remarks>
/// <para>
/// The engine sends <see cref="Command"/>, reads up to the prompt or to <see cref="SecretPattern"/>, and types the enable secret when the pattern matched. It never types the secret without
/// that match, and it types it once. Whether the privileged mode was reached is decided by the <see cref="PlatformMode.Enable"/> rule in <see cref="PromptSpec.Modes"/>, not by the reply.
/// </para>
/// <para>
/// <see cref="SecretPattern"/> must be <b>anchored</b> to the end of a line or of the text. A pattern such as <c>ssword</c> matches the word anywhere, so a <c>sudo</c> lecture that says
/// <c>the password you type will not be visible</c> is taken for the question and the secret is typed ahead of the real prompt. A pattern that requires the colon and the end of the text
/// can only match a last line that is waiting for input. The end of a line (<c>$</c> with <see cref="RegexOptions.Multiline"/>) is not enough: it also matches every earlier
/// line of the text, so a notice that ends in a colon would be taken for the question.
/// </para>
/// <para>
/// A device can print a question that reads like the one for the secret and is not: a firewall without an enable password asks to set one. <see cref="NoticePattern"/> recognizes what the device prints there.
/// When it matches what arrived since <see cref="Command"/>, the engine types neither the secret nor the Enter key, leaves the question with the interrupt sequence of the terminal, and fails the mode change with
/// <see cref="NoticeMessage"/>.
/// </para>
/// </remarks>
public sealed record EnableSpec
{
	/// <summary>Gets the command that enters the privileged mode.</summary>
	/// <value>One line of printable text, for example <c>enable</c> or <c>sudo -s</c>.</value>
	public required string Command { get; init; }

	/// <summary>Gets the regular expression that recognizes the request for the secret.</summary>
	/// <value>A .NET regular expression anchored to the end of a line or of the text.</value>
	public required string SecretPattern { get; init; }

	/// <summary>Gets the options <see cref="SecretPattern"/> is evaluated with.</summary>
	/// <value><see cref="RegexOptions.IgnoreCase"/> by default.</value>
	public RegexOptions SecretPatternOptions { get; init; } = RegexOptions.IgnoreCase;

	/// <summary>Gets the command that leaves the privileged mode.</summary>
	/// <value>One line of printable text, for example <c>disable</c> or <c>exit</c>.</value>
	public required string ExitCommand { get; init; }

	/// <summary>Gets the regular expression that recognizes a notice after which nothing is answered.</summary>
	/// <value>A .NET regular expression matched against everything that arrived since the command that enters the privileged mode, or <see langword="null"/> (the default) when the platform prints none. It is set together with <see cref="NoticeMessage"/>.</value>
	public string? NoticePattern { get; init; }

	/// <summary>Gets the options <see cref="NoticePattern"/> is evaluated with.</summary>
	/// <value><see cref="RegexOptions.None"/> by default.</value>
	public RegexOptions NoticePatternOptions { get; init; } = RegexOptions.None;

	/// <summary>Gets the message of the failure when <see cref="NoticePattern"/> matched.</summary>
	/// <value>A fixed text that quotes nothing of the device, or <see langword="null"/> (the default) when <see cref="NoticePattern"/> is not set.</value>
	public string? NoticeMessage { get; init; }

	/// <summary>Adds every problem with this part of the descriptor to a list.</summary>
	/// <param name="path">The path of this part.</param>
	/// <param name="violations">The list.</param>
	internal void Validate(string path, List<PlatformViolation> violations)
	{
		DescriptorChecks.Command(violations, $"{path}.{nameof(Command)}", Command);
		DescriptorChecks.Command(violations, $"{path}.{nameof(ExitCommand)}", ExitCommand);
		DescriptorChecks.Pattern(violations, $"{path}.{nameof(SecretPattern)}", SecretPattern, SecretPatternOptions);
		DescriptorChecks.Pattern(violations, $"{path}.{nameof(NoticePattern)}", NoticePattern, NoticePatternOptions, required: false);

		if (NoticePattern is null != string.IsNullOrWhiteSpace(NoticeMessage))
		{
			DescriptorChecks.Add(violations, $"{path}.{nameof(NoticeMessage)}", "A notice and the message of its failure are set together.");
		}

		if (!string.IsNullOrEmpty(SecretPattern) && !Engine.PatternCheck.IsEndAnchored(SecretPattern))
		{
			DescriptorChecks.Add(violations, $"{path}.{nameof(SecretPattern)}", "The expression must be anchored to the end of a line or of the text ($, \\z or \\Z), so that prose which mentions the word is not taken for the question.");
		}
	}
}
