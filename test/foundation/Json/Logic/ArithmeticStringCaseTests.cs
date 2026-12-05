// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.Logic;

/// <summary>
/// Runs the cases for arithmetic, strings and the operator aliases.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ArithmeticStringCaseTests
{
	/// <summary>
	/// Gets the cases this class runs.
	/// </summary>
	public static TheoryData<string, string> Cases => JsonLogicCases.Rows("ArithmeticString", "Aliases");

	[Theory]
	[MemberData(nameof(Cases))]
	public void Case_BehavesAsTheCaseFileSays(string file, string description)
		=> JsonLogicCases.Verify(file, description);
}
