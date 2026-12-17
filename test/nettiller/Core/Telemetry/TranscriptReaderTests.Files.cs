// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Files;

namespace GoldBull.NetTiller.Core.Telemetry;

public sealed partial class TranscriptReaderTests
{
	/// <summary>Verifies that a file written as bytes, with the line ends and the byte order mark a tool may add, reads through the file methods.</summary>
	[Fact]
	public async Task ReadFilesAsync_WithAFileThatStartsWithAByteOrderMark_ReadsIt()
	{
		// Arrange
		byte[] content = [.. Encoding.UTF8.GetPreamble(), .. _utf8.GetBytes(Lines("\r\n", HeaderLine(_id), J("{'t':1,'d':'read','x':'one'}")))];
		string path = _temp.WriteFile("bom.ndjson", content);

		// Act
		SessionRecording recording = await TranscriptReader.ReadFilesAsync([path], Ct);

		// Assert
		Assert.Equal("one", Assert.Single(recording.Entries).Text);
	}

	/// <summary>Verifies that bytes that are not UTF-8 are refused with the fixed message and without the bytes.</summary>
	[Fact]
	public async Task ReadFilesAsync_WithBytesThatAreNotUtf8_IsRefused()
	{
		// Arrange
		byte[] content = [.. _utf8.GetBytes(Lines("\n", HeaderLine(_id)) + J("{'t':1,'d':'read','x':'" + PLANTED)), 0xFF, 0xFE, .. _utf8.GetBytes(J("'}") + "\n")];
		string path = _temp.WriteFile("binary.ndjson", content);

		// Act
		InvalidDataException refusal = await RefusedAsync(async () => await TranscriptReader.ReadFilesAsync([path], Ct));

		// Assert
		Assert.Equal(TranscriptNdjson.ENCODING_INVALID_MESSAGE, refusal.Message);
	}

	/// <summary>Verifies that files of different sessions, kinds or device types are refused: the headers must agree.</summary>
	/// <param name="secondHeaderIsAnotherSession">Whether the second file names another session.</param>
	/// <param name="secondDeviceType">The device type of the second file.</param>
	/// <param name="secondKind">The kind of the second file.</param>
	[Theory]
	[InlineData(true, "linux", "cli")]
	[InlineData(false, "junos", "cli")]
	[InlineData(false, "linux", "rpc")]
	public async Task ReadFilesAsync_WithHeadersThatDisagree_IsRefused(bool secondHeaderIsAnotherSession, string secondDeviceType, string secondKind)
	{
		// Arrange
		string first = WriteFile("a-1.ndjson", Lines("\n", HeaderLine(_id, segment: 1), J("{'t':1,'d':'read','x':'one'}")));
		string second = WriteFile("a-2.ndjson", Lines("\n", HeaderLine(secondHeaderIsAnotherSession ? Guid.CreateVersion7() : _id, segment: 2, kind: secondKind, deviceType: secondDeviceType), J("{'t':2,'d':'read','x':'two'}")));

		// Act
		InvalidDataException refusal = await RefusedAsync(async () => await TranscriptReader.ReadFilesAsync([first, second], Ct));

		// Assert
		Assert.Equal(TranscriptNdjson.SESSION_MISMATCH_MESSAGE, refusal.Message);
	}

	/// <summary>Verifies that segment numbers other than 1 to n are refused: a gap, a repeat, and a first file that is not segment one.</summary>
	/// <param name="segments">The segment numbers of the files.</param>
	[Theory]
	[MemberData(nameof(SegmentNumbersThatAreNotOneToN))]
	public async Task ReadFilesAsync_WithSegmentsThatAreNotOneToN_IsRefused(int[] segments)
	{
		// Arrange
		string[] paths =
		[
			.. segments.Select((segment, index) => WriteFile($"b-{index}.ndjson", Lines("\n", HeaderLine(_id, segment: segment), J("{'t':1,'d':'read','x':'x'}")))),
		];

		// Act
		InvalidDataException refusal = await RefusedAsync(async () => await TranscriptReader.ReadFilesAsync(paths, Ct));

		// Assert
		Assert.Equal(TranscriptNdjson.SEGMENT_GAP_MESSAGE, refusal.Message);
	}

	/// <summary>Verifies that the end marker is allowed in the last segment only: a file that ends with it and is followed by another one is refused.</summary>
	[Fact]
	public async Task ReadFilesAsync_WithAnEndMarkerBeforeTheLastSegment_IsRefused()
	{
		// Arrange
		string first = WriteFile("c-1.ndjson", Lines("\n", HeaderLine(_id, segment: 1), J("{'t':1,'d':'read','x':'one'}"), EndLine()));
		string second = WriteFile("c-2.ndjson", Lines("\n", HeaderLine(_id, segment: 2), J("{'t':2,'d':'read','x':'two'}")));

		// Act
		InvalidDataException refusal = await RefusedAsync(async () => await TranscriptReader.ReadFilesAsync([second, first], Ct));

		// Assert
		Assert.Equal(TranscriptNdjson.AFTER_END_MESSAGE, refusal.Message);
	}

	/// <summary>Verifies that a file that does not follow the format is refused when it is given with others, and that a file may not be given twice.</summary>
	[Fact]
	public async Task ReadFilesAsync_WithABrokenFileAmongOthers_IsRefused()
	{
		// Arrange
		string good = WriteFile("d-1.ndjson", Lines("\n", HeaderLine(_id, segment: 1), J("{'t':1,'d':'read','x':'one'}")));
		string broken = WriteFile("d-2.ndjson", Lines("\n", HeaderLine(_id, segment: 2), J($"{{'t':2,'d':'read','x':'{PLANTED}','extra':true}}")));

		// Act
		InvalidDataException broke = await RefusedAsync(async () => await TranscriptReader.ReadFilesAsync([good, broken], Ct));
		InvalidDataException twice = await RefusedAsync(async () => await TranscriptReader.ReadFilesAsync([good, good], Ct));

		// Assert
		Assert.Equal(TranscriptNdjson.UNKNOWN_FIELD_MESSAGE, broke.Message);
		Assert.Equal(TranscriptNdjson.SEGMENT_GAP_MESSAGE, twice.Message);
	}
}
