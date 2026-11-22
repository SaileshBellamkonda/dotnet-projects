// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Apps.Cli.TextExtract.Harness;

namespace GoldBull.Apps.Cli.TextExtract.Bundle;

/// <summary>
/// Tests of the format of the platform file (section 4 of docs/dev/textextract/converter-spec.md): UTF-8 with LF or CRLF line ends and an optional byte-order
/// mark, one platform name per line, blank lines ignored, <c>#</c> starts a comment, white space around the name is dropped, the name is
/// lower-case letters, digits and underscores, and the marker <c>no-templates</c> may follow it. A name that is not valid, is listed twice
/// or is followed by anything else, and a file without a name, are usage errors that name the line.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PlatformFileParsingTests
{
	/// <summary>Gets the labels of the files that list the platform <c>linux</c> (and platforms with the marker that no entry matches) in a different way each.</summary>
	public static TheoryData<string> FilesThatListLinux => new()
	{
		"plain",
		"no-final-line-end",
		"crlf",
		"byte-order-mark",
		"byte-order-mark-and-crlf",
		"comments-and-blank-lines",
		"trailing-comment",
		"comment-without-a-space",
		"blanks-around-the-name",
		"tabs-around-the-name",
		"blank-lines-with-blanks",
		"crlf-comments",
		"marker-lines",
		"marker-with-tab-and-comment",
		"marker-with-many-blanks",
		"names-of-digits-and-underscores",
		"digit-name-with-the-marker",
	};

	/// <summary>Gets the labels of the files that are not valid, with the line the error is on and the text it names.</summary>
	public static TheoryData<string, int, string> InvalidFiles => new()
	{
		{ "upper-case", 1, "Linux" },
		{ "hyphen", 1, "cisco-ios" },
		{ "dot", 1, "cisco.ios" },
		{ "non-ascii-letter", 1, "linüx" },
		{ "slash", 1, "a/b" },
		{ "star", 1, ".*" },
		{ "after-comments-and-blank-lines", 4, "bad-name" },
		{ "after-crlf-lines", 3, "Bad" },
		{ "after-a-byte-order-mark-in-the-middle", 2, "﻿linux" },
		{ "name-with-inner-blank", 1, "ios" },
		{ "misspelled-marker", 1, "no-template" },
		{ "marker-twice", 1, "no-templates" },
		{ "marker-first", 1, "no-templates" },
		{ "upper-case-marker", 1, "No-Templates" },
		{ "marker-and-more", 1, "extra" },
		{ "duplicate", 2, "linux" },
		{ "duplicate-with-marker", 3, "linux" },
		{ "duplicate-after-comments", 5, "linux" },
	};

	/// <summary>Gets the labels of the files that list no platform.</summary>
	public static TheoryData<string> FilesWithoutAName => new()
	{
		"empty",
		"line-feed-only",
		"blank-lines-only",
		"comments-only",
		"byte-order-mark-only",
	};

	/// <summary>Gets platform names the format accepts: lower-case letters, digits and underscores in any order and of any length.</summary>
	public static TheoryData<string> ValidNames => new()
	{
		"a",
		"_",
		"9",
		"3com_os",
		"a_1_b",
		"__",
		"x_y",
		"abcdefghijklmnopqrstuvwxyz0123456789_abcdefghijklmnopqrstuvwxyz0123456789_abcdefghijklmnopqrstuvwxyz0123456789",
	};

	/// <summary>Every way to write the file, with comments, blank lines, white space, CRLF, a byte-order mark and the marker, lists the same platforms.</summary>
	/// <param name="label">Which file to write.</param>
	[Theory]
	[MemberData(nameof(FilesThatListLinux))]
	public void Run_PlatformFileInAnyAllowedForm_KeepsTheEntriesOfTheListedPlatform(string label)
	{
		// Arrange
		using BundleWorkspace workspace = new();
		PlatformSamples.Populate(workspace);
		string file = PlatformSamples.WritePlatformsBytes(workspace, FileBytes(label));

		// Act
		ProbeResult result = workspace.Run("--platforms", file);

		// Assert
		result.AssertExitCode(0);
		BundleAssert.Files(
			workspace.SnapshotOutput(),
			PlatformSamples.ExpectedFiles(
				["linux_a", "set_a", "set_b", "shared"],
				PlatformSamples.FilteredCatalog(
					PlatformSamples.FILE_NAME,
					"catalog 1",
					string.Empty,
					"# Entries are grouped by platform.",
					string.Empty,
					"entry `linux` `show linux` uses linux_a",
					"entry `linux` `show set` uses set_a, set_b",
					"entry `linux` `show shared` uses shared")));
	}

	/// <summary>A name that is not valid, is listed twice or is followed by something other than the marker is a usage error that names the line and the text.</summary>
	/// <param name="label">Which file to write.</param>
	/// <param name="line">The line the error is on.</param>
	/// <param name="text">The text the message names.</param>
	[Theory]
	[MemberData(nameof(InvalidFiles))]
	public void Run_InvalidPlatformFile_ExitsTwoNamingTheLineAndTheText(string label, int line, string text)
	{
		// Arrange
		using BundleWorkspace workspace = new();
		PlatformSamples.Populate(workspace);
		workspace.AddPreviousBundle();
		TreeSnapshot before = workspace.SnapshotOutput();
		string file = PlatformSamples.WritePlatformsBytes(workspace, FileBytes(label));

		// Act
		ProbeResult result = workspace.Run("--platforms", file);

		// Assert
		BundleAssert.UsageError(result);
		string error = result.StandardError;
		Assert.Contains("line " + Texts.Inv(line) + ":", error, StringComparison.Ordinal);
		Assert.Contains("'" + text + "'", error, StringComparison.Ordinal);
		Assert.Contains(PlatformSamples.FILE_NAME, error, StringComparison.Ordinal);
		before.AssertSameAs(workspace.SnapshotOutput(), "The output directory");
	}

	/// <summary>A duplicate names the line of the first appearance.</summary>
	[Fact]
	public void Run_PlatformListedTwice_NamesTheLineOfTheFirstAppearance()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		PlatformSamples.Populate(workspace);
		string file = PlatformSamples.WritePlatforms(workspace, "# first", "linux", "", "cisco_ios", "linux");

		// Act
		ProbeResult result = workspace.Run("--platforms", file);

		// Assert
		BundleAssert.UsageError(result);
		Assert.Contains("line 5: the platform 'linux' is already listed on line 2", result.StandardError, StringComparison.Ordinal);
	}

	/// <summary>A file that lists no platform would remove every entry: a usage error.</summary>
	/// <param name="label">Which file to write.</param>
	[Theory]
	[MemberData(nameof(FilesWithoutAName))]
	public void Run_PlatformFileWithoutAName_ExitsTwoAndChangesNothing(string label)
	{
		// Arrange
		using BundleWorkspace workspace = new();
		PlatformSamples.Populate(workspace);
		workspace.AddPreviousBundle();
		TreeSnapshot before = workspace.SnapshotOutput();
		string file = PlatformSamples.WritePlatformsBytes(workspace, FileBytes(label));

		// Act
		ProbeResult result = workspace.Run("--platforms", file);

		// Assert
		BundleAssert.UsageError(result);
		Assert.Contains("lists no platform", result.StandardError, StringComparison.Ordinal);
		before.AssertSameAs(workspace.SnapshotOutput(), "The output directory");
	}

	/// <summary>Letters, digits and underscores in any order make a valid name; with the marker such a name needs no entry.</summary>
	/// <param name="name">The name.</param>
	[Theory]
	[MemberData(nameof(ValidNames))]
	public void Run_ValidNameWithTheMarker_IsAccepted(string name)
	{
		// Arrange
		using BundleWorkspace workspace = new();
		PlatformSamples.Populate(workspace);
		string file = PlatformSamples.WritePlatforms(workspace, "linux", name + " no-templates");

		// Act
		ProbeResult result = workspace.Run("--platforms", file);

		// Assert
		result.AssertExitCode(0);
	}

	private static byte[] FileBytes(string label)
	{
		byte[] bom = [0xEF, 0xBB, 0xBF];
		return label switch
		{
			"plain" => Utf8("linux\n"),
			"no-final-line-end" => Utf8("linux"),
			"crlf" => Utf8("linux\r\n"),
			"byte-order-mark" => [.. bom, .. Utf8("linux\n")],
			"byte-order-mark-and-crlf" => [.. bom, .. Utf8("# platforms\r\nlinux\r\n")],
			"comments-and-blank-lines" => Utf8("# the platforms\n\n   # indented comment\nlinux\n\n# end\n"),
			"trailing-comment" => Utf8("linux # the only one\n"),
			"comment-without-a-space" => Utf8("linux#the only one\n"),
			"blanks-around-the-name" => Utf8("   linux   \n"),
			"tabs-around-the-name" => Utf8("\t\tlinux\t \n"),
			"blank-lines-with-blanks" => Utf8("  \n\t\nlinux\n \t \n"),
			"crlf-comments" => Utf8("# one\r\n\r\nlinux # two\r\n# three\r\n"),
			"marker-lines" => Utf8("frr no-templates\nlinux\nnokia_srl no-templates\n"),
			"marker-with-tab-and-comment" => Utf8("frr\tno-templates # on purpose\nlinux\n"),
			"marker-with-many-blanks" => Utf8("  frr   \t  no-templates   \nlinux\n"),
			"names-of-digits-and-underscores" => Utf8("3com_os no-templates\n_ no-templates\nlinux\n"),
			"digit-name-with-the-marker" => Utf8("a1 no-templates\nlinux\n"),
			"upper-case" => Utf8("Linux\n"),
			"hyphen" => Utf8("cisco-ios\n"),
			"dot" => Utf8("cisco.ios\n"),
			"non-ascii-letter" => Utf8("linüx\n"),
			"slash" => Utf8("a/b\n"),
			"star" => Utf8(".*\n"),
			"after-comments-and-blank-lines" => Utf8("# one\n\nlinux\nbad-name\n"),
			"after-crlf-lines" => Utf8("linux\r\n\r\nBad\r\n"),
			"after-a-byte-order-mark-in-the-middle" => Utf8("cisco_ios\n﻿linux\n"),
			"name-with-inner-blank" => Utf8("cisco ios\n"),
			"misspelled-marker" => Utf8("frr no-template\n"),
			"marker-twice" => Utf8("frr no-templates no-templates\n"),
			"marker-first" => Utf8("no-templates frr\n"),
			"upper-case-marker" => Utf8("frr No-Templates\n"),
			"marker-and-more" => Utf8("frr no-templates extra\n"),
			"duplicate" => Utf8("linux\nlinux\n"),
			"duplicate-with-marker" => Utf8("linux\ncisco_ios\nlinux no-templates\n"),
			"duplicate-after-comments" => Utf8("# a\nlinux\n\n# b\nlinux # again\n"),
			"empty" => [],
			"line-feed-only" => Utf8("\n"),
			"blank-lines-only" => Utf8("  \n\t\n\r\n"),
			"comments-only" => Utf8("# linux\n  # cisco_ios\n"),
			"byte-order-mark-only" => bom,
			_ => throw new ArgumentOutOfRangeException(nameof(label), label, "Unknown case."),
		};
	}

	private static byte[] Utf8(string text)
	{
		return Texts.Utf8().GetBytes(text);
	}
}
