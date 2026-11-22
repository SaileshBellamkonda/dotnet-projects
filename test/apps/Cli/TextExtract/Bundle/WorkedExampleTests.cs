// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Apps.Cli.TextExtract.Harness;

namespace GoldBull.Apps.Cli.TextExtract.Bundle;

/// <summary>
/// Tests of the small worked example of section 4 of docs/dev/textextract/converter-spec.md: the source directory, the command <c>convert src out</c>, the report line by
/// line and every file of the output directory byte for byte, and the properties of the written bytes (section 4 of docs/dev/textextract/converter-spec.md, "Files are read
/// as UTF-8 ... written byte for byte").
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WorkedExampleTests
{
	/// <summary>Gets the names of the files of the output directory of the example.</summary>
	public static TheoryData<string> OutputFileNames
	{
		get
		{
			TheoryData<string> names = new();
			foreach (string name in WorkedExample.OutputNames)
			{
				names.Add(name);
			}

			return names;
		}
	}

	/// <summary>The command of the example, with the relative paths the specification writes, ends with exit code 0 and the report of the specification.</summary>
	[Fact]
	public void Run_WorkedExampleWithRelativePaths_ExitsZeroWithTheReportOfTheSpecification()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		WorkedExample.Populate(workspace);

		// Act
		ProbeResult result = workspace.RunWith(["convert", "src", "out"], workspace.Root);

		// Assert
		result.AssertExitCode(0);
		Assert.Equal(WorkedExample.ExpectedReport, result.ReportLines);
	}

	/// <summary>The output directory of the example holds exactly the six files of the specification and nothing else.</summary>
	[Fact]
	public void Run_WorkedExample_WritesExactlyTheSixFilesOfTheSpecification()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		WorkedExample.Populate(workspace);

		// Act
		ProbeResult result = workspace.Run();

		// Assert
		result.AssertExitCode(0);
		Assert.Equal(WorkedExample.OutputNames.ToArray(), workspace.SnapshotOutput().Paths.ToArray());
	}

	/// <summary>Each file of the output directory of the example has, byte for byte, the text the specification gives.</summary>
	/// <param name="name">The name of the output file.</param>
	[Theory]
	[MemberData(nameof(OutputFileNames))]
	public void Run_WorkedExample_WritesTheFileWithTheBytesOfTheSpecification(string name)
	{
		// Arrange
		using BundleWorkspace workspace = new();
		WorkedExample.Populate(workspace);
		string expected = WorkedExample.ExpectedOutput[name];

		// Act
		ProbeResult result = workspace.Run();

		// Assert
		result.AssertExitCode(0);
		TreeSnapshot output = workspace.SnapshotOutput();
		Assert.Equal(expected, output.TextOf(name));
		Assert.Equal(Texts.Utf8().GetBytes(expected), output.BytesOf(name));
	}

	/// <summary>Standard output is UTF-8 without a byte-order mark, ends the report with a line feed and uses no carriage return.</summary>
	[Fact]
	public void Run_WorkedExample_WritesTheReportAsUtf8WithLineFeedsAndAFinalLineFeed()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		WorkedExample.Populate(workspace);

		// Act
		ProbeResult result = workspace.Run();

		// Assert
		result.AssertExitCode(0);
		byte[] bytes = result.StandardOutputBytes;
		Assert.NotEmpty(bytes);
		Assert.False(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF, "Standard output starts with a byte-order mark.");
		Assert.DoesNotContain((byte)'\r', bytes);
		Assert.Equal((byte)'\n', bytes[^1]);
		Assert.Equal(Texts.Utf8().GetBytes(string.Join('\n', WorkedExample.ExpectedReport) + "\n"), bytes);
	}

	/// <summary>The converter reads the source directory and never changes it.</summary>
	[Fact]
	public void Run_WorkedExample_LeavesTheSourceDirectoryUnchanged()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		WorkedExample.Populate(workspace);
		TreeSnapshot before = workspace.SnapshotSource();

		// Act
		ProbeResult result = workspace.Run();

		// Assert
		result.AssertExitCode(0);
		before.AssertSameAs(workspace.SnapshotSource(), "The source directory");
	}

	/// <summary>The same arguments and files give the same files and the same report, into a new directory and over an existing bundle.</summary>
	[Fact]
	public void Run_WorkedExampleRepeated_GivesTheSameFilesAndTheSameReport()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		WorkedExample.Populate(workspace);
		string otherOutput = Path.Combine(workspace.Root, "other-out");

		// Act
		ProbeResult first = workspace.Run();
		TreeSnapshot firstOutput = workspace.SnapshotOutput();
		ProbeResult second = workspace.RunWith(["convert", workspace.Source, otherOutput]);
		TreeSnapshot secondOutput = TreeSnapshot.Take(otherOutput);
		ProbeResult third = workspace.Run();
		TreeSnapshot thirdOutput = workspace.SnapshotOutput();

		// Assert
		first.AssertExitCode(0);
		second.AssertExitCode(0);
		third.AssertExitCode(0);
		Assert.Equal(first.StandardOutputBytes, second.StandardOutputBytes);
		Assert.Equal(first.StandardOutputBytes, third.StandardOutputBytes);
		firstOutput.AssertSameAs(secondOutput, "The second output directory");
		firstOutput.AssertSameAs(thirdOutput, "The output directory after a repeated run");
	}
}
