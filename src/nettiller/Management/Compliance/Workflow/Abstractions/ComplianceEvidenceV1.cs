// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance.Workflow;

/// <summary>
/// One line of a configuration that made a rule fail, with secrets redacted.
/// </summary>
/// <param name="RuleId">The rule that failed.</param>
/// <param name="LineNumber">The number of the line in the archived text.</param>
/// <param name="Line">The redacted line.</param>
/// <remarks>The line is configuration text and is kept in the history, so a host has to allow evidence before any is sent. A line that is as long as the
/// longest one a report holds stands without its last word, which the cut may have left in part.</remarks>
public sealed record ComplianceEvidenceV1(string RuleId, int LineNumber, string Line)
{
	/// <summary>Returns the rule and the line number, never the line, so that a printed result puts no configuration into a log.</summary>
	/// <returns>The description.</returns>
	public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"ComplianceEvidenceV1 {{ RuleId = {RuleId}, LineNumber = {LineNumber} }}");
}
