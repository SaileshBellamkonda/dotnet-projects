// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;
using System.Text.Json;

namespace GoldBull.AgentDotNet.Execution.Optional;

/// <summary>
/// Tests for <see cref="StrykerReportReader"/>, with a report in the schema of the mutation testing elements.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class StrykerReportReaderTests
{
	[Fact]
	public void Read_Report_ListsTheUncaughtMutants()
	{
		string root = Path.GetFullPath(Path.GetTempPath());
		string report = """
			{"schemaVersion":"2","files":{"Lib/Calc.cs":{"language":"cs","source":"","mutants":[
				{"id":"1","mutatorName":"Arithmetic mutation","replacement":"a  -\n b","status":"Survived","location":{"start":{"line":3,"column":1},"end":{"line":3,"column":6}}},
				{"id":"2","mutatorName":"Block removal mutation","replacement":"{}","status":"NoCoverage","location":{"start":{"line":2,"column":1},"end":{"line":2,"column":2}}},
				{"id":"3","mutatorName":"Arithmetic mutation","replacement":"a * b","status":"Killed","location":{"start":{"line":3,"column":1},"end":{"line":3,"column":6}}},
				{"id":"4","mutatorName":"Arithmetic mutation","replacement":"a / b","status":"CompileError","location":{"start":{"line":3,"column":1},"end":{"line":3,"column":6}}}
			]}}}
			""";

		(int tested, IReadOnlyList<string> survivors, bool incomplete) = StrykerReportReader.Read(Encoding.UTF8.GetBytes(report), root);

		Assert.Equal(3, tested);
		Assert.False(incomplete);
		Assert.Equal(
			["Lib/Calc.cs:2 Block removal mutation: {} (no test runs it)", "Lib/Calc.cs:3 Arithmetic mutation: a - b"],
			survivors);
	}

	[Theory]
	[InlineData("Pending")]
	[InlineData("RuntimeError")]
	[InlineData("SomethingNew")]
	public void Read_MutantThatDidNotRun_IsIncomplete(string status)
	{
		string report = """
			{"files":{"Lib/Calc.cs":{"mutants":[{"mutatorName":"Arithmetic mutation","status":"Killed"},{"mutatorName":"Arithmetic mutation","status":"STATUS"}]}}}
			""".Replace("STATUS", status, StringComparison.Ordinal);

		(int tested, _, bool incomplete) = StrykerReportReader.Read(Encoding.UTF8.GetBytes(report), Path.GetTempPath());

		Assert.Equal(1, tested);
		Assert.True(incomplete);
	}

	[Theory]
	[InlineData("{}")]
	[InlineData("not json")]
	public void Read_OtherText_Throws(string report)
		=> Assert.ThrowsAny<JsonException>(() => StrykerReportReader.Read(Encoding.UTF8.GetBytes(report), Path.GetTempPath()));
}
