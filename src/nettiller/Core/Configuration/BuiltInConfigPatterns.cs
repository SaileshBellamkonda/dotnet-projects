// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// The built-in volatile-line patterns of <see cref="ConfigNormalizer"/>: lines that a device rewrites on every read (or
/// every save) without the configuration having changed.
/// </summary>
/// <remarks>
/// <para>
/// The list is ordered by family. Every entry has an identifier, the families it applies to, a regular expression and one sentence of
/// evidence. Each expression describes a line shape of the platform family it names (or of every family, for a shared entry), is matched against a single line, is
/// culture invariant and carries a match timeout.
/// </para>
/// <para>
/// <see cref="VolatileLinePattern.Evidence"/> is free text that the code never parses: it says what the device prints and why the line
/// differs between two reads of an unchanged configuration. An entry is added only together with a device fact (a vendor document or a
/// recorded device transcript) and a test row that pins its line shape. An entry for which no vendor document was found says so and is
/// pinned by the repository tests alone. The evidence policy is described in <c>docs/guide/nettiller/15-known-limitations.md</c>.
/// </para>
/// </remarks>
internal static partial class BuiltInConfigPatterns
{
	private const int TIMEOUT_MILLISECONDS = 500;

	private const RegexOptions OPTIONS = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

	/// <summary>Gets every built-in pattern, in application order.</summary>
	internal static IReadOnlyList<VolatileLinePattern> All { get; } =
	[
		new("common.uptime-comment", ConfigFamily.All, UptimeComment(),
			"Some devices and shells print an uptime comment inside the configuration text; it differs on every read. Pinned by repository tests; no vendor document was found."),
	];

	[GeneratedRegex(@"^\s*[!#;]+\s*(?:system\s+)?up ?time\b.*$", OPTIONS, TIMEOUT_MILLISECONDS)]
	private static partial Regex UptimeComment();
}
