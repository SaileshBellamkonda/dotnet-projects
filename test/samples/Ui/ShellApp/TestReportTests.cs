// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui.ShellApp.Selenium;

/// <summary>
/// That <see cref="TestReport"/> writes to the file the environment names and to no other place, without a browser.
/// </summary>
/// <remarks>In the collection of the browser tests, so that none of them writes a line while the variable names another file.</remarks>
[Collection(nameof(ShellBrowserCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class TestReportTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Write_WithTheVariableSet_AppendsEachTextAsALineOfThatFile()
	{
		string directory = Path.Combine(Path.GetTempPath(), $"goldbull-shellapp-test-report-{Guid.NewGuid():N}");
		string path = Path.Combine(directory, "nested", "report.txt");
		string? previous = Environment.GetEnvironmentVariable(TestReport.FILE_VARIABLE);
		try
		{
			Environment.SetEnvironmentVariable(TestReport.FILE_VARIABLE, path);

			TestReport.Write("first text");
			TestReport.Write("second text");

			string[] expected = ["first text", "second text"];
			Assert.Equal(expected, File.ReadAllLines(path));
		}
		finally
		{
			Environment.SetEnvironmentVariable(TestReport.FILE_VARIABLE, previous);
			DeleteIfThere(directory);
		}
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Write_WithTheVariableUnsetOrEmpty_WritesNothingAndDoesNotFail(string? value)
	{
		string directory = Path.Combine(Path.GetTempPath(), $"goldbull-shellapp-test-report-{Guid.NewGuid():N}");
		string path = Path.Combine(directory, "report.txt");
		string? previous = Environment.GetEnvironmentVariable(TestReport.FILE_VARIABLE);
		try
		{
			// A file that exists shows that what follows does not touch it, whatever the variable named before.
			Environment.SetEnvironmentVariable(TestReport.FILE_VARIABLE, path);
			TestReport.Write("kept");
			Environment.SetEnvironmentVariable(TestReport.FILE_VARIABLE, value);

			Exception? failure = Record.Exception(() => TestReport.Write("nobody asked for this"));

			Assert.Null(failure);
			Assert.Equal("kept", Assert.Single(File.ReadAllLines(path)));
		}
		finally
		{
			Environment.SetEnvironmentVariable(TestReport.FILE_VARIABLE, previous);
			DeleteIfThere(directory);
		}
	}

	private static void DeleteIfThere(string directory)
	{
		if (Directory.Exists(directory))
		{
			Directory.Delete(directory, recursive: true);
		}
	}
}
