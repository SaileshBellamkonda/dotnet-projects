// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Net;

namespace GoldBull.Architecture;

/// <summary>
/// One finding of <see cref="CommittedReferenceRules"/>.
/// </summary>
/// <param name="FilePath">The tracked file the finding is in, relative to the repository root with forward slashes.</param>
/// <param name="Line">The 1-based line of the finding.</param>
/// <param name="Rule">The rule that fired.</param>
/// <param name="Match">The matched text (for a Markdown link, the link target as written).</param>
/// <param name="Reason">A one-line explanation of why the match is out of bounds.</param>
internal sealed record CommittedReferenceViolation(string FilePath, int Line, CommittedReferenceRule Rule, string Match, string Reason)
{
	/// <summary>
	/// Renders the finding as one line for an assertion message.
	/// </summary>
	/// <returns>The file, line, rule, matched text and reason.</returns>
	public string Format() => $"{FilePath}:{Line}: {Rule} '{Match}' - {Reason}";
}
