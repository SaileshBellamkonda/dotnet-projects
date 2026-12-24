// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance;

/// <summary>
/// The question that a rule asks of a configuration.
/// </summary>
public sealed class ComplianceCheck
{
	internal ComplianceCheck()
	{
	}

	/// <summary>Gets what the check asks.</summary>
	public ComplianceCheckKind Kind { get; internal init; }

	/// <summary>Gets the literal of the line the check is about; for a section check, of the parent line.</summary>
	/// <value>The literal, or <see langword="null"/>; see <see cref="ComplianceLinePattern.Literal"/>.</value>
	public string? Literal { get; internal init; }

	/// <summary>Gets the expression of the line the check is about; for a section check, of the parent line.</summary>
	/// <value>The expression, or <see langword="null"/>; see <see cref="ComplianceLinePattern.Regex"/>.</value>
	public string? Regex { get; internal init; }

	/// <summary>Gets <see cref="Regex"/> as the loader compiled it, for the linear engine.</summary>
	internal Regex? Expression { get; init; }

	/// <summary>Gets whether a section check fails when no block has a matching parent line.</summary>
	/// <value><see langword="false"/> when the pack does not set it: a configuration without such a block then passes the check.</value>
	public bool RequireSection { get; internal init; }

	/// <summary>Gets the checks that every block of a section check must meet; empty for the other kinds.</summary>
	public IReadOnlyList<ComplianceCheck> Checks { get; internal init; } = [];

	/// <summary>Gets the lines of an ordered check, first to last; empty for the other kinds.</summary>
	public IReadOnlyList<ComplianceLinePattern> Lines { get; internal init; } = [];
}
