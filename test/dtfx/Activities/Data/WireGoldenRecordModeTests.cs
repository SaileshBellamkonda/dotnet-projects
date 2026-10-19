// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Xunit.Sdk;

namespace GoldBull.DTFx.Activities.Data;

/// <summary>
/// Verifies the recording mode of <see cref="WireGolden"/>: it writes the golden file and ends the test as skipped, so that a run with a record directory left in the environment never passes
/// without comparing. The directory is passed in, so the process environment is not touched.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WireGoldenRecordModeTests
{
	/// <summary>Verifies that recording writes the JSON of the value and then skips the test, naming the file and the variable to leave out.</summary>
	[Fact]
	public void AssertMatches_WithARecordDirectory_WritesTheGoldenAndSkipsTheTest()
	{
		// Arrange
		DirectoryInfo directory = Directory.CreateTempSubdirectory("wire-golden-");
		try
		{
			// Act
			// Record.Exception would hand the skip to the test runner, which would report this test as skipped: the skip is caught by its type.
			SkipException? skip = null;
			try
			{
				WireGolden.AssertMatches(new Dictionary<string, int> { ["answer"] = 42 }, "Recorded", directory.FullName);
			}
			catch (SkipException ex)
			{
				skip = ex;
			}

			// Assert
			string path = Path.Combine(directory.FullName, "Recorded.json");
			Assert.NotNull(skip);
			Assert.Contains(path, skip.Message, StringComparison.Ordinal);
			Assert.Contains(WireGolden.RECORD_DIRECTORY_VARIABLE, skip.Message, StringComparison.Ordinal);
			Assert.Contains("\"answer\": 42", File.ReadAllText(path), StringComparison.Ordinal);
		}
		finally
		{
			directory.Delete(recursive: true);
		}
	}
}
