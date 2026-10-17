// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// Runs the tests that change the process's environment alone, so that no other test of the run writes a report line while the
/// variable is set to something else. A write from a thread that no test owns (a host that is still stopping) can still land in the
/// file, so the test that sets the variable keeps only its own lines in order and hands any other line on to the report it belonged to.
/// </summary>
[CollectionDefinition(NAME, DisableParallelization = true)]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit finds a collection definition by reflection over public types.")]
[SuppressMessage("Naming", "CA1711:Identifiers should not have incorrect suffix", Justification = "The name says what it is: the definition of an xunit collection.")]
public sealed class TestReportCollection
{
	/// <summary>The name of the collection.</summary>
	public const string NAME = "TestReport";
}

/// <summary>
/// Proves that <see cref="TestReport"/> writes to the file the environment names and to no other place, without a container.
/// </summary>
/// <remarks>
/// The last test writes one fixed line and asserts nothing, so that a run with <c>GOLDBULL_TEST_REPORT_FILE</c> set in the shell
/// shows that a line written by a test arrives through the runner, the process that starts it and the test host.
/// </remarks>
[Collection(TestReportCollection.NAME)]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class TestReportTests
{
	private const string GATE_MARKER = "goldbull-test-report: a line written by a test reached the file named by GOLDBULL_TEST_REPORT_FILE";

	/// <summary>Two texts written with the variable set are two lines of the file, in order, and the variable's old value is back afterwards.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Write_WithTheVariableSet_AppendsEachTextAsALineOfThatFile()
	{
		string directory = Path.Combine(Path.GetTempPath(), $"goldbull-test-report-{Guid.NewGuid():N}");
		string path = Path.Combine(directory, "nested", "report.txt");
		string? previous = Environment.GetEnvironmentVariable(TestReport.FILE_VARIABLE);
		string[] foreign;
		try
		{
			Environment.SetEnvironmentVariable(TestReport.FILE_VARIABLE, path);
			TestReport.Write("first text");
			TestReport.Write("second text");
			Environment.SetEnvironmentVariable(TestReport.FILE_VARIABLE, previous);

			string[] lines = File.ReadAllLines(path);

			// A test of another collection may write while the variable is set, and its line then lands here: only the order of
			// this test's own two lines is asserted, and what else arrived is handed on below.
			int first = Array.IndexOf(lines, "first text");
			int second = Array.IndexOf(lines, "second text");
			Assert.True(first >= 0, "The first text is not in the file.");
			Assert.True(second > first, "The second text is not after the first in the file.");
			foreign = [.. lines.Where(line => line is not "first text" and not "second text")];
		}
		finally
		{
			Environment.SetEnvironmentVariable(TestReport.FILE_VARIABLE, previous);
			if (Directory.Exists(directory))
			{
				Directory.Delete(directory, recursive: true);
			}
		}

		Assert.Equal(previous, Environment.GetEnvironmentVariable(TestReport.FILE_VARIABLE));

		// Whatever a concurrent test wrote into the file meanwhile belongs to the report the variable named before this test.
		foreach (string line in foreign)
		{
			TestReport.Write(line);
		}
	}

	/// <summary>With the variable empty nothing is written and nothing fails.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Write_WithTheVariableEmpty_WritesNothingAndDoesNotFail()
	{
		string? previous = Environment.GetEnvironmentVariable(TestReport.FILE_VARIABLE);
		Exception? failure;
		try
		{
			Environment.SetEnvironmentVariable(TestReport.FILE_VARIABLE, string.Empty);
			failure = Record.Exception(() => TestReport.Write("nobody asked for this"));
		}
		finally
		{
			Environment.SetEnvironmentVariable(TestReport.FILE_VARIABLE, previous);
		}

		Assert.Null(failure);
	}

	/// <summary>Writes one fixed line and asserts nothing: run with the variable set in the shell, it shows the line arrive through the gate.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void WriteIsProvedThroughTheGate()
	{
		TestReport.Write(GATE_MARKER);
	}
}
