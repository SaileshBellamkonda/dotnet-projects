// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Drivers;

/// <summary>
/// A question a device may ask while it commits, and the answer the engine types.
/// </summary>
/// <remarks>
/// <para>
/// IOS-XR asks whether to go on when the configuration is large, whether to commit although other sessions committed in the meantime, and, for <c>commit replace</c>, whether to replace the whole
/// running configuration. The engine watches the reply to the commit line for the <see cref="Pattern"/> of every question it has not answered yet, besides the prompt. A question that matches is answered
/// once with <see cref="Answer"/>, and the read goes on. A question that <see cref="Aborts"/> the commit is answered too (the answer declines), and the engine then fails the commit with a
/// <see cref="DeviceConfigException"/> after it read the prompt that follows.
/// </para>
/// <para>
/// Only the reply is searched, never the echo of the commit line: a comment that contains the text of a question does not answer a question that was not asked.
/// </para>
/// </remarks>
public sealed record CommitQuestion
{
	/// <summary>Gets the regular expression that recognizes the question.</summary>
	/// <value>A .NET regular expression that does not match the empty string.</value>
	public required string Pattern { get; init; }

	/// <summary>Gets the options <see cref="Pattern"/> is evaluated with.</summary>
	/// <value><see cref="RegexOptions.None"/> by default.</value>
	public RegexOptions Options { get; init; } = RegexOptions.None;

	/// <summary>Gets the line typed to answer the question.</summary>
	/// <value>One line of printable text; it may be empty, which types the Enter key.</value>
	public required string Answer { get; init; }

	/// <summary>Gets whether the answer declines the commit.</summary>
	/// <value><see langword="false"/> by default. When <see langword="true"/> the engine types the answer, reads the prompt, and fails the commit.</value>
	public bool Aborts { get; init; }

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
	}
}
