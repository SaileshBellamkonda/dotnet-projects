// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Files;

namespace GoldBull.NetTiller.Core.Telemetry;

public sealed partial class TranscriptReaderTests
{
	/// <summary>Verifies that a canceled token stops every reading method with an <see cref="OperationCanceledException"/>.</summary>
	[Fact]
	public async Task Read_WithACanceledToken_Throws()
	{
		// Arrange
		string path = WriteFile(FileName(_id, 1), Lines("\n", HeaderLine(_id), J("{'t':1,'d':'read','x':'x'}")));
		using CancellationTokenSource canceled = new();
		await canceled.CancelAsync();

		// Act and Assert
		await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await TranscriptReader.ReadAsync(Reader(Lines("\n", HeaderLine(_id))), canceled.Token));
		await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await TranscriptReader.ReadFilesAsync([path], canceled.Token));
		await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await TranscriptReader.ReadSessionAsync(Root, _id, canceled.Token));
		await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await TranscriptStreamReader.OpenAsync(Reader(Lines("\n", HeaderLine(_id))), canceled.Token));
	}

	/// <summary>Verifies that a cancel between two entries stops the enumeration of the stream reader at the next line.</summary>
	[Fact]
	public async Task ReadEntriesAsync_WhenCanceledBetweenEntries_StopsAtTheNextLine()
	{
		// Arrange
		using CancellationTokenSource source = CancellationTokenSource.CreateLinkedTokenSource(Ct);
		string text = Lines("\n", HeaderLine(_id), J("{'t':1,'d':'read','x':'one'}"), J("{'t':2,'d':'read','x':'two'}"), J("{'t':3,'d':'read','x':'three'}"));
		await using TranscriptStreamReader reader = await TranscriptStreamReader.OpenAsync(Reader(text), source.Token);
		List<TranscriptEntry> seen = [];

		// Act
		await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
		{
			await foreach (TranscriptEntry entry in reader.ReadEntriesAsync(source.Token).ConfigureAwait(false))
			{
				seen.Add(entry);
				await source.CancelAsync();
			}
		});

		// Assert
		Assert.Equal("one", Assert.Single(seen).Text);
	}

	/// <summary>Verifies that the stream reader yields the same session, the same entries and the same truncation as the materialized reader over the same text, and that disposing it disposes the text reader.</summary>
	[Fact]
	public async Task TranscriptStreamReader_OverTheSameText_YieldsWhatReadAsyncReturns()
	{
		// Arrange
		string text = Lines(
			"\r\n",
			HeaderLine(_id, kind: "rpc", deviceType: "junos"),
			J("{'t':1.5,'d':'write','x':'get-config'}"),
			J("{'t':2.25,'d':'read','x':'<rpc-reply/>','cut':900}"),
			J("{'t':3,'d':'close'}"),
			EndLine());
		SessionRecording whole = await TranscriptReader.ReadAsync(Reader(text), Ct);
		StringReader source = Reader(text);
		List<TranscriptEntry> streamed = [];

		// Act
		TranscriptStreamReader reader = await TranscriptStreamReader.OpenAsync(source, Ct);
		bool truncatedBefore = reader.IsTruncated;
		await foreach (TranscriptEntry entry in reader.ReadEntriesAsync(Ct).ConfigureAwait(false))
		{
			streamed.Add(entry);
		}

		bool truncatedAfter = reader.IsTruncated;
		await reader.DisposeAsync();
		await reader.DisposeAsync();

		// Assert
		Assert.Equal(whole.Session, reader.Session);
		Assert.Equal(whole.Entries, streamed);
		Assert.Equal(3, streamed.Count);
		Assert.False(truncatedBefore);
		Assert.True(truncatedAfter);
		Assert.Equal(whole.IsTruncated, truncatedAfter);
		Assert.Throws<ObjectDisposedException>(() => source.ReadLine());
	}

	/// <summary>Verifies that a header that is refused disposes the text reader, because ownership passed to the call.</summary>
	[Fact]
	public async Task TranscriptStreamReader_OpenAsyncWithARefusedHeader_DisposesTheReader()
	{
		// Arrange
		StringReader source = Reader("not a header\n");

		// Act
		await Assert.ThrowsAsync<InvalidDataException>(async () => await TranscriptStreamReader.OpenAsync(source, Ct));

		// Assert
		Assert.Throws<ObjectDisposedException>(() => source.ReadLine());
	}

	/// <summary>Verifies that a canceled token passed to the opening call disposes the text reader the call took over.</summary>
	[Fact]
	public async Task TranscriptStreamReader_OpenAsyncWithACanceledToken_DisposesTheReader()
	{
		// Arrange
		StringReader source = Reader(Lines("\n", HeaderLine(_id)));
		using CancellationTokenSource canceled = new();
		await canceled.CancelAsync();

		// Act
		await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await TranscriptStreamReader.OpenAsync(source, canceled.Token));

		// Assert
		Assert.Throws<ObjectDisposedException>(() => source.ReadLine());
	}

	/// <summary>Verifies that the entries cannot be read once the reader is disposed, whether or not the text reader under it objects (a plain text reader keeps answering after its disposal).</summary>
	[Fact]
	public async Task TranscriptStreamReader_ReadEntriesAsyncAfterDisposal_Throws()
	{
		// Arrange
		await using TranscriptStreamReader reader = await TranscriptStreamReader.OpenAsync(new PlainReader(Lines("\n", HeaderLine(_id), J("{'t':1,'d':'read','x':'one'}"))), Ct);
		await reader.DisposeAsync();

		// Act and Assert
		await Assert.ThrowsAsync<ObjectDisposedException>(async () =>
		{
			await foreach (TranscriptEntry entry in reader.ReadEntriesAsync(Ct).ConfigureAwait(false))
			{
				Assert.NotNull(entry.Text);
			}
		});
	}

	/// <summary>Verifies that the entries are read once.</summary>
	[Fact]
	public async Task TranscriptStreamReader_ReadEntriesAsync_CanBeEnumeratedOnce()
	{
		// Arrange
		await using TranscriptStreamReader reader = await TranscriptStreamReader.OpenAsync(Reader(Lines("\n", HeaderLine(_id), J("{'t':1,'d':'read','x':'one'}"))), Ct);
		await foreach (TranscriptEntry entry in reader.ReadEntriesAsync(Ct).ConfigureAwait(false))
		{
			Assert.Equal("one", entry.Text);
		}

		// Act and Assert
		await Assert.ThrowsAsync<InvalidOperationException>(async () =>
		{
			await foreach (TranscriptEntry entry in reader.ReadEntriesAsync(Ct).ConfigureAwait(false))
			{
				Assert.NotNull(entry.Text);
			}
		});
	}

	/// <summary>Verifies that the stream reader refuses what the materialized reader refuses, when the enumeration reaches it, after the entries before it were yielded.</summary>
	[Fact]
	public async Task TranscriptStreamReader_WithABrokenLineLate_YieldsTheEntriesBeforeItThenIsRefused()
	{
		// Arrange
		string text = Lines("\n", HeaderLine(_id), J("{'t':1,'d':'read','x':'one'}"), J($"{{'t':2,'d':'read','x':'{PLANTED}','extra':1}}"));
		await using TranscriptStreamReader reader = await TranscriptStreamReader.OpenAsync(Reader(text), Ct);
		List<TranscriptEntry> seen = [];

		// Act
		InvalidDataException refusal = await RefusedAsync(async () =>
		{
			await foreach (TranscriptEntry entry in reader.ReadEntriesAsync(Ct).ConfigureAwait(false))
			{
				seen.Add(entry);
			}
		});

		// Assert
		Assert.Equal(TranscriptNdjson.UNKNOWN_FIELD_MESSAGE, refusal.Message);
		Assert.Equal("one", Assert.Single(seen).Text);
	}

	/// <summary>Verifies that the original length is part of the equality of an entry, so that a cut entry is not equal to the whole entry with the same text.</summary>
	[Fact]
	public void TranscriptEntry_OriginalLength_IsPartOfTheEquality()
	{
		// Arrange
		TranscriptEntry whole = new(TimeSpan.FromSeconds(1), TranscriptDirection.Read, "text");
		TranscriptEntry cut = whole with { OriginalLength = 10 };

		// Act and Assert
		Assert.Null(whole.OriginalLength);
		Assert.NotEqual(whole, cut);
		Assert.Equal(cut, new TranscriptEntry(TimeSpan.FromSeconds(1), TranscriptDirection.Read, "text") { OriginalLength = 10 });
	}
}
