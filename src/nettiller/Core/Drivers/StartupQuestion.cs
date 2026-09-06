// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Drivers;

/// <summary>
/// A question a device asks before it shows its first prompt, and the answer the engine types.
/// </summary>
/// <remarks>
/// <para>
/// A device that has never been configured asks whether to run its setup dialog as soon as a session reaches it (a console behind a terminal server, a device that was just reset). While a session is
/// prepared, the engine watches the text before the first prompt for the <see cref="Pattern"/> of every question it has not answered yet. A question that matches is answered once with
/// <see cref="Answer"/>, and the read goes on until the prompt. A question that comes back is not answered again, and a question is looked for in this one read only: a command that prints the same
/// words later is never answered.
/// </para>
/// <para>
/// <see cref="Pattern"/> must be <b>anchored</b> to the end of the text (<c>$</c>, <c>\z</c> or <c>\Z</c>), as the secret pattern of <see cref="EnableSpec"/> must be: only text that ends in the question
/// can be waiting for the answer, so a banner that quotes the question is not answered.
/// </para>
/// </remarks>
public sealed record StartupQuestion
{
	/// <summary>Gets the regular expression that recognizes the question.</summary>
	/// <value>A .NET regular expression, anchored to the end of the text, that does not match the empty string.</value>
	public required string Pattern { get; init; }

	/// <summary>Gets the options <see cref="Pattern"/> is evaluated with.</summary>
	/// <value><see cref="RegexOptions.None"/> by default.</value>
	public RegexOptions Options { get; init; } = RegexOptions.None;

	/// <summary>Gets the line typed to answer the question.</summary>
	/// <value>One line of printable text; it may be empty, which types the Enter key.</value>
	public required string Answer { get; init; }

	/// <summary>Adds every problem with this question to a list.</summary>
	/// <param name="path">The path of this question.</param>
	/// <param name="violations">The list.</param>
	internal void Validate(string path, List<PlatformViolation> violations)
	{
		DescriptorChecks.Pattern(violations, $"{path}.{nameof(Pattern)}", Pattern, Options);
		DescriptorChecks.Command(violations, $"{path}.{nameof(Answer)}", Answer, required: false);

		if (Answer is null)
		{
			DescriptorChecks.Add(violations, $"{path}.{nameof(Answer)}", "An answer is required; the empty text types the Enter key.");
		}

		if (!string.IsNullOrEmpty(Pattern) && !Engine.PatternCheck.IsEndAnchored(Pattern))
		{
			DescriptorChecks.Add(violations, $"{path}.{nameof(Pattern)}", "The expression must be anchored to the end of the text ($, \\z or \\Z), so that a banner which quotes the question is not answered.");
		}
	}
}
