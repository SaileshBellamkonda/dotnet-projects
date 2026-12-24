// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance;

/// <summary>
/// One line that a check looks for: a literal or an expression.
/// </summary>
public sealed class ComplianceLinePattern
{
	internal ComplianceLinePattern()
	{
	}

	/// <summary>Gets the words that a line starts with, in which <c>&lt;redacted&gt;</c> stands for a hidden value and <c>&lt;any&gt;</c> for one word. The line may not go on with the last word.</summary>
	/// <value>The literal, or <see langword="null"/> when the line is named by <see cref="Regex"/>.</value>
	public string? Literal { get; internal init; }

	/// <summary>Gets the expression that a line matches.</summary>
	/// <value>The expression, or <see langword="null"/> when the line is named by <see cref="Literal"/>.</value>
	public string? Regex { get; internal init; }

	/// <summary>Gets <see cref="Regex"/> as the loader compiled it, for the linear engine.</summary>
	internal Regex? Expression { get; init; }
}
