// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract.Registration;

/// <summary>
/// A parser double that a host registers in place of the TextExtract parser: it parses every call into one record that says where it came from.
/// </summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container.")]
internal sealed class ReplacementCliOutputParser : ICliOutputParser
{
	/// <summary>The value of the <c>source</c> field of the record that every call returns.</summary>
	internal const string SOURCE = "replacement";

	/// <inheritdoc/>
	public ParseOutcome TryParse(string platform, string command, string rawOutput, string? hostname = null, string? templateName = null, CancellationToken cancellationToken = default) =>
		new(
			ParseStatus.Parsed,
			[new ParsedRecord(new Dictionary<string, string> { ["source"] = SOURCE }, new Dictionary<string, IReadOnlyList<string>>())]);
}
