// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Drivers;

/// <summary>
/// One rule that maps the prompt a device printed to the mode of the session.
/// </summary>
/// <remarks>
/// <para>
/// The pattern is evaluated against the last prompt (its last line, or all of it for a prompt that spans lines). The rules of a platform are tried in order and the first match decides, so
/// the specific rules come first: a Cisco configuration prompt <c>router(config)#</c> also ends in <c>#</c>, therefore <c>\)#</c> is listed before <c>#</c>.
/// </para>
/// </remarks>
public sealed record ModeRule
{
	/// <summary>Gets the mode a matching prompt means.</summary>
	/// <value>Any <see cref="PlatformMode"/> except <see cref="PlatformMode.Unknown"/>.</value>
	public required PlatformMode Mode { get; init; }

	/// <summary>Gets the regular expression that recognizes the prompt of the mode.</summary>
	/// <value>A .NET regular expression that does not match the empty string.</value>
	public required string Pattern { get; init; }

	/// <summary>Gets the options the expression is evaluated with.</summary>
	/// <value><see cref="RegexOptions.None"/> by default.</value>
	public RegexOptions Options { get; init; } = RegexOptions.None;

	/// <summary>Adds every problem with this rule to a list.</summary>
	/// <param name="path">The path of this rule.</param>
	/// <param name="violations">The list.</param>
	internal void Validate(string path, List<PlatformViolation> violations)
	{
		if (!Enum.IsDefined(Mode) || Mode == PlatformMode.Unknown)
		{
			DescriptorChecks.Add(violations, $"{path}.{nameof(Mode)}", "A rule must name a known mode.");
		}

		DescriptorChecks.Pattern(violations, $"{path}.{nameof(Pattern)}", Pattern, Options);
	}
}
