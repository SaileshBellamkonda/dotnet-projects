// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance;

/// <summary>
/// A line of a redacted configuration that a result rests on.
/// </summary>
public sealed record ComplianceEvidence
{
	/// <summary>Gets the number of the line, the first line being 1.</summary>
	public required int LineNumber { get; init; }

	/// <summary>Gets the line as the redacted configuration holds it.</summary>
	public required string Line { get; init; }
}
