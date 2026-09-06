// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Drivers;

/// <summary>
/// A pattern that recognizes a rejection in a device reply, with the evidence it was written from.
/// </summary>
/// <remarks>
/// <para>
/// Patterns are evaluated case-exactly unless <see cref="Options"/> says otherwise, because a device prints its rejections in a fixed case and a case-insensitive pattern also matches ordinary text.
/// The pattern is applied to the reply of the command the <see cref="Scope"/> names, with the echo of the command and the prompt taken away.
/// </para>
/// <para>
/// <see cref="Source"/> and <see cref="Origin"/> are mandatory: a rejection pattern is a claim about what a device prints, and a claim without a capture behind it is a guess. A
/// platform that has devices to test against should carry only <see cref="PatternOrigin.Capture"/> patterns. The validator does not enforce it and no test asserts it for the built-in platforms, so it is a review item.
/// </para>
/// </remarks>
public sealed record ErrorPattern
{
	/// <summary>Gets the regular expression.</summary>
	/// <value>A .NET regular expression that does not match the empty string.</value>
	public required string Pattern { get; init; }

	/// <summary>Gets the options the expression is evaluated with.</summary>
	/// <value><see cref="RegexOptions.None"/> by default.</value>
	public RegexOptions Options { get; init; } = RegexOptions.None;

	/// <summary>Gets the reply the expression is evaluated against.</summary>
	/// <value><see cref="ErrorScope.ConfigLine"/> by default.</value>
	public ErrorScope Scope { get; init; } = ErrorScope.ConfigLine;

	/// <summary>Gets how well the evidence behind the pattern is known.</summary>
	public required PatternOrigin Origin { get; init; }

	/// <summary>Gets the capture, transcript, document, or platform the pattern was taken from.</summary>
	/// <value>A non-empty single line naming the evidence. It never holds device output.</value>
	public required string Source { get; init; }

	/// <summary>Adds every problem with this pattern to a list.</summary>
	/// <param name="path">The path of this pattern.</param>
	/// <param name="violations">The list.</param>
	internal void Validate(string path, List<PlatformViolation> violations)
	{
		DescriptorChecks.Pattern(violations, $"{path}.{nameof(Pattern)}", Pattern, Options);

		if (!Enum.IsDefined(Scope))
		{
			DescriptorChecks.Add(violations, $"{path}.{nameof(Scope)}", "The scope is not a defined scope.");
		}

		if (!Enum.IsDefined(Origin))
		{
			DescriptorChecks.Add(violations, $"{path}.{nameof(Origin)}", "The origin is not a defined origin.");
		}

		if (string.IsNullOrWhiteSpace(Source) || DescriptorChecks.HasControlCharacter(Source))
		{
			DescriptorChecks.Add(violations, $"{path}.{nameof(Source)}", "The source must name the evidence in one non-empty line.");
		}
	}
}
