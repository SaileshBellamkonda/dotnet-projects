// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// One finding of a source-scan rule: where it is, which rule it breaks and why.
/// </summary>
/// <param name="File">The repository-relative path, using forward slashes.</param>
/// <param name="Line">The one-based line, or 0 when the finding concerns the whole file or its name.</param>
/// <param name="Rule">A short name of the broken rule.</param>
/// <param name="Detail">What was found.</param>
internal readonly record struct SourceViolation(string File, int Line, string Rule, string Detail)
{
	/// <summary>
	/// Renders the finding as <c>path(line): [rule] detail</c>, the shape that editors and CI logs make clickable.
	/// </summary>
	/// <returns>The rendered finding.</returns>
	public override string ToString() => $"{File}({Line}): [{Rule}] {Detail}";
}

/// <summary>
/// One forbidden construct: a short id, the pattern that finds it in code and the reason it is forbidden.
/// </summary>
/// <param name="Id">The short name of the pattern, shown in findings.</param>
/// <param name="Regex">The pattern, matched against code in which comments and string literals are blanked.</param>
/// <param name="Why">Why the construct is forbidden, shown in findings.</param>
internal sealed record BannedPattern(string Id, Regex Regex, string Why);

/// <summary>
/// Runs a list of <see cref="BannedPattern"/> over C# code. The patterns see <see cref="CSharpSourceFile.Code"/>, so a
/// forbidden call named in a comment, a documentation comment or a string is not a finding, while one that sits in a
/// preprocessor-disabled region still is.
/// </summary>
internal static class SourcePatternRules
{
	/// <summary>
	/// Finds every occurrence of every pattern in a file.
	/// </summary>
	/// <param name="file">The parsed file.</param>
	/// <param name="patterns">The forbidden constructs.</param>
	/// <param name="rule">The name of the rule, for example <c>reflection</c>; a finding's rule is this name followed by the pattern id.</param>
	/// <returns>One finding per occurrence, in line order; empty when the file is clean.</returns>
	public static IReadOnlyList<SourceViolation> Scan(CSharpSourceFile file, IReadOnlyList<BannedPattern> patterns, string rule)
	{
		ArgumentNullException.ThrowIfNull(file);
		ArgumentNullException.ThrowIfNull(patterns);
		ArgumentException.ThrowIfNullOrWhiteSpace(rule);

		return
		[
			.. patterns
				.SelectMany(pattern => pattern.Regex.Matches(file.Code)
					.Select(match => new SourceViolation(
						file.RelativePath,
						file.LineOf(match.Index),
						$"{rule} {pattern.Id}",
						$"'{CollapseWhitespace(match.Value)}' is forbidden: {pattern.Why}")))
				.OrderBy(static violation => violation.Line)
				.ThenBy(static violation => violation.Rule, StringComparer.Ordinal)
		];
	}

	/// <summary>
	/// Reduces every run of white space in a matched text to a single space, so a match that spans lines reads on one line.
	/// </summary>
	/// <param name="value">The matched text.</param>
	/// <returns>The text with its white space collapsed.</returns>
	private static string CollapseWhitespace(string value) => string.Join(' ', value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}
