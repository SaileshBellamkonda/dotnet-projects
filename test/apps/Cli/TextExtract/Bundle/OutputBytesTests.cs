// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Apps.Cli.TextExtract.Harness;

namespace GoldBull.Apps.Cli.TextExtract.Bundle;

/// <summary>
/// Tests of the bytes the converter reads and writes (section 4 of docs/dev/textextract/converter-spec.md): files are read as UTF-8 (a byte-order mark and any line ending are
/// accepted) and written as UTF-8 without byte-order mark, with LF line ends and a final LF; <c>LICENSE</c> is copied byte for byte.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class OutputBytesTests
{
	private static ReadOnlySpan<byte> ByteOrderMark => [0xEF, 0xBB, 0xBF];

	/// <summary>Gets the labels of the ways the same legacy file can be written: line endings, final line ending and byte-order mark.</summary>
	public static TheoryData<string> LegacyForms => new() { "lf", "lf-without-final-line-end", "crlf", "crlf-with-byte-order-mark", "cr-only", "lf-with-byte-order-mark" };

	/// <summary>The licence is copied byte for byte: CR LF line ends, trailing blanks, non-ASCII text and no final line end all stay.</summary>
	[Fact]
	public void Run_LicenseWithCrLfAndNoFinalLineEnd_IsCopiedByteForByte()
	{
		// Arrange
		byte[] license = Texts.Utf8().GetBytes("Copyright (c) 2024 Jörg Müller  \t\r\nLicensed under the Apache License, Version 2.0.\r\n\r\n日本語 licence line\r\nlast line without a terminator");
		using BundleWorkspace workspace = new();
		workspace.AddMinimalCollection();
		workspace.AddSourceBytes("LICENSE", license);

		// Act
		ProbeResult result = workspace.Run();

		// Assert
		result.AssertExitCode(0);
		Assert.Equal(license, workspace.SnapshotOutput().BytesOf("LICENSE"));
	}

	/// <summary>A licence that starts with a byte-order mark keeps it: the copy does not decode and encode the text.</summary>
	[Fact]
	public void Run_LicenseWithByteOrderMarkAndLoneCarriageReturns_IsCopiedByteForByte()
	{
		// Arrange
		byte[] license = [.. ByteOrderMark, .. Texts.Utf8().GetBytes("old Mac line\rsecond line\r\rthird\n")];
		using BundleWorkspace workspace = new();
		workspace.AddMinimalCollection();
		workspace.AddSourceBytes("LICENSE", license);

		// Act
		ProbeResult result = workspace.Run();

		// Assert
		result.AssertExitCode(0);
		Assert.Equal(license, workspace.SnapshotOutput().BytesOf("LICENSE"));
	}

	/// <summary>
	/// A template written with any line ending, with or without a final one and with or without a byte-order mark gives the same bytes:
	/// UTF-8 without byte-order mark, LF line ends, a final LF, and a comment with non-ASCII text kept.
	/// </summary>
	/// <param name="form">How the legacy file is written.</param>
	[Theory]
	[MemberData(nameof(LegacyForms))]
	public void Run_TemplateInAnyLegacyForm_WritesUtf8WithLfLineEndsAndAFinalLf(string form)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(form);
		string[] lines =
		[
			"# Leading comment ünïcödé 日本語 \U0001F600",
			@"Value A (\S+)",
			"",
			"Start",
			"  # indented note",
			"  ^a ${A} -> Record",
		];
		using BundleWorkspace workspace = new();
		workspace.AddMinimalCollection();
		workspace.AddSourceBytes("a.textfsm", Encode(lines, form));

		// Act
		ProbeResult result = workspace.Run();

		// Assert
		result.AssertExitCode(0);
		TreeSnapshot output = workspace.SnapshotOutput();
		string expected = SampleTexts.ConvertedTemplate(
			SampleTexts.DEFAULT_PREFIX + "a.textfsm",
			SampleTexts.DEFAULT_TAG,
			"textextract 1",
			"",
			"# Leading comment ünïcödé 日本語 \U0001F600",
			@"field A `\S+`",
			"",
			"state Start",
			"  # indented note",
			"  match `a {{A}}` then emit");
		Assert.Equal(expected, output.TextOf("a.textextract"));
		Assert.Equal(Texts.Utf8().GetBytes(expected), output.BytesOf("a.textextract"));
	}

	/// <summary>An index written in any legacy form gives the same catalog bytes.</summary>
	/// <param name="form">How the legacy file is written.</param>
	[Theory]
	[MemberData(nameof(LegacyForms))]
	public void Run_IndexInAnyLegacyForm_WritesUtf8WithLfLineEndsAndAFinalLf(string form)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(form);
		string[] lines =
		[
			"# index note äöü",
			SampleTexts.INDEX_HEADER,
			"",
			"a.textfsm, .*, p, show a",
		];
		using BundleWorkspace workspace = new();
		workspace.AddMinimalCollection();
		workspace.AddSourceBytes("index", Encode(lines, form));

		// Act
		ProbeResult result = workspace.Run();

		// Assert
		result.AssertExitCode(0);
		TreeSnapshot output = workspace.SnapshotOutput();
		string expected = SampleTexts.ConvertedCatalog(
			SampleTexts.DEFAULT_PREFIX + "index",
			SampleTexts.DEFAULT_TAG,
			"catalog 1",
			"",
			"# index note äöü",
			"",
			"entry `p` `show a` uses a");
		Assert.Equal(expected, output.TextOf("index.textextract-catalog"));
		Assert.Equal(Texts.Utf8().GetBytes(expected), output.BytesOf("index.textextract-catalog"));
	}

	/// <summary>Every converted file is UTF-8 without byte-order mark, has no carriage return and ends with one line feed.</summary>
	[Fact]
	public void Run_CrLfSource_WritesNoByteOrderMarkNoCarriageReturnAndAFinalLfInEveryConvertedFile()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddMinimalCollection();
		workspace.AddSourceBytes("a.textfsm", Encode(Texts.SplitLines(SampleTexts.GoodLegacy()).ToArray(), "crlf-with-byte-order-mark"));
		workspace.AddSourceBytes("index", Encode(Texts.SplitLines(SampleTexts.LegacyIndex("a")).ToArray(), "crlf-with-byte-order-mark"));

		// Act
		ProbeResult result = workspace.Run();

		// Assert
		result.AssertExitCode(0);
		TreeSnapshot output = workspace.SnapshotOutput();
		foreach (string name in new[] { "a.textextract", "index.textextract-catalog", "NTC_TEMPLATES_VERSION" })
		{
			byte[] bytes = output.BytesOf(name);
			Assert.False(bytes.AsSpan().StartsWith(ByteOrderMark), $"'{name}' starts with a byte-order mark.");
			Assert.DoesNotContain((byte)'\r', bytes);
			Assert.Equal((byte)'\n', bytes[^1]);
		}
	}

	private static byte[] Encode(string[] lines, string form)
	{
		string terminator = form switch
		{
			"lf" or "lf-without-final-line-end" or "lf-with-byte-order-mark" => "\n",
			"crlf" or "crlf-with-byte-order-mark" => "\r\n",
			"cr-only" => "\r",
			_ => throw new ArgumentOutOfRangeException(nameof(form), form, "Unknown form."),
		};
		string text = string.Join(terminator, lines);
		if (form != "lf-without-final-line-end")
		{
			text += terminator;
		}

		byte[] body = Texts.Utf8().GetBytes(text);
		return form.EndsWith("byte-order-mark", StringComparison.Ordinal) ? [.. ByteOrderMark, .. body] : body;
	}
}
