// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.Logic;

/// <summary>
/// Runs the cases for <c>length</c>, <c>sort</c> and <c>slice</c>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ExtensionArrayCaseTests
{
	/// <summary>
	/// Gets the cases this class runs.
	/// </summary>
	public static TheoryData<string, string> Cases => JsonLogicCases.Rows("ExtensionArray");

	[Theory]
	[MemberData(nameof(Cases))]
	public void Case_BehavesAsTheCaseFileSays(string file, string description)
		=> JsonLogicCases.Verify(file, description);
}
