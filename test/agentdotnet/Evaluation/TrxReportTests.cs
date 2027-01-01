// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Evaluation;

/// <summary>
/// Covers reading a TRX report.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TrxReportTests
{
	[Fact]
	public void Read_ShouldReturnEachResultWithItsOutcome()
	{
		string directory = Directory.CreateTempSubdirectory("evaluation").FullName;
		try
		{
			string path = Path.Combine(directory, "a.trx");
			File.WriteAllText(path, """
				<?xml version="1.0" encoding="utf-8"?>
				<TestRun xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010">
					<Results>
						<UnitTestResult testName="A.Passes" outcome="Passed" />
						<UnitTestResult testName="A.Fails(value: &quot;x&quot;)" outcome="Failed" />
						<UnitTestResult testName="A.Skipped" outcome="NotExecuted" />
					</Results>
				</TestRun>
				""");

			IReadOnlyList<TrxResult> results = TrxReport.Read(path);

			Assert.Equal(
				[new TrxResult("A.Passes", "Passed"), new TrxResult("A.Fails(value: \"x\")", "Failed"), new TrxResult("A.Skipped", "NotExecuted")],
				results);
		}
		finally
		{
			Directory.Delete(directory, recursive: true);
		}
	}
}
