// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Execution.Optional;

/// <summary>
/// Tests for <see cref="ApiCompatOutput"/>, with lines as the tool prints them.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ApiCompatOutputTests
{
	[Fact]
	public void Read_Differences_AreFindingsWithoutTheAssemblyPaths()
	{
		string output = """
			API compatibility errors between '/b/Lib.dll' (left) and '/c/Lib.dll' (right):
			CP0002: Member 'void Lib.Type.Removed()' exists on /b/Lib.dll but not on /c/Lib.dll
			API breaking changes found. If those are intentional, the APICompat suppression file can be updated.
			""";

		(CheckOutcome outcome, IReadOnlyList<string> breaks) = ApiCompatOutput.Read(1, output, "/b/Lib.dll", "/c/Lib.dll");

		Assert.Equal(CheckOutcome.Findings, outcome);
		Assert.Equal("CP0002: Member 'void Lib.Type.Removed()' exists on baseline but not on current", Assert.Single(breaks));
	}

	[Theory]
	[InlineData(0, "APICompat ran successfully without finding any breaking changes.", CheckOutcome.Clean)]
	[InlineData(0, "", CheckOutcome.NotRun)]
	[InlineData(1, "Run \"dotnet tool restore\" to make the \"apicompat\" command available.", CheckOutcome.NotRun)]
	public void Read_NoDifference_IsCleanOnlyWhenTheToolSaysSo(int exitCode, string output, CheckOutcome expected)
	{
		(CheckOutcome outcome, IReadOnlyList<string> breaks) = ApiCompatOutput.Read(exitCode, output, "/b/Lib.dll", "/c/Lib.dll");

		Assert.Equal(expected, outcome);
		Assert.Empty(breaks);
	}
}
