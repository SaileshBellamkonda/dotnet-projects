// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Apps.Cli.TextExtract.Harness;

namespace GoldBull.Apps.Cli.TextExtract.Bundle;

/// <summary>
/// Tests of <see cref="BundleWriter.TryWrite"/> when the write itself fails: the bundle of an earlier run is still there, byte for byte, and no half-written file is left behind.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class BundleWriterTests
{
	private static byte[] Bytes(string text) => Texts.Utf8().GetBytes(text);

	/// <summary>
	/// A file that cannot be written (here one in a directory that does not exist) fails the write after the files before it were staged: the earlier bundle, its stale files and the files of other names are exactly as they were, and no staged file stays.
	/// </summary>
	[Fact]
	public void TryWrite_WhenALaterFileCannotBeWritten_LeavesTheEarlierBundleAndEveryOtherFileAsTheyWere()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddPreviousBundle();
		TreeSnapshot before = workspace.SnapshotOutput();
		BundleFile[] files =
		[
			new() { Name = "LICENSE", Content = Bytes("new licence\n") },
			new() { Name = "fresh.textextract", Content = Bytes("fresh\n") },
			new() { Name = "no-such-directory/broken.textextract", Content = Bytes("broken\n") },
		];

		// Act
		bool written = BundleWriter.TryWrite(workspace.Output, files, out string? error);

		// Assert
		Assert.False(written);
		Assert.NotNull(error);
		before.AssertSameAs(workspace.SnapshotOutput(), "The output directory");
	}

	/// <summary>
	/// A write that succeeds leaves exactly the files of the bundle and the files of other names, and no staged file.
	/// </summary>
	[Fact]
	public void TryWrite_OverAnEarlierBundle_LeavesOnlyTheNewBundleAndTheOtherFiles()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddPreviousBundle();
		BundleFile[] files =
		[
			new() { Name = "LICENSE", Content = Bytes("new licence\n") },
			new() { Name = "fresh.textextract", Content = Bytes("fresh\n") },
		];

		// Act
		bool written = BundleWriter.TryWrite(workspace.Output, files, out string? error);

		// Assert
		Assert.True(written);
		Assert.Null(error);
		TreeSnapshot after = workspace.SnapshotOutput();
		Assert.Equal(["LICENSE", "README.md", "fresh.textextract", "notes.txt"], after.TopLevelFiles.Order(StringComparer.Ordinal));
		Assert.Equal("new licence\n", after.TextOf("LICENSE"));
		Assert.Equal("my notes\n", after.TextOf("notes.txt"));
	}
}
