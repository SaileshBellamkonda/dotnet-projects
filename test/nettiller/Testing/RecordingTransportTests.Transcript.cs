// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing;

public sealed partial class RecordingTransportTests
{
	/// <summary>
	/// Verifies that an entry that the transcript failed to take once is kept and written by the next flush, not lost with the failure.
	/// </summary>
	[Fact]
	public async Task Entries_AfterATransientAppendFailure_AreWrittenByTheNextFlush()
	{
		// Arrange
		MemoryTranscript transcript = new() { FailNextAppendWith = new IOException("The store is busy.") };
		TransportDouble inner = new();
		await using RecordingTransport transport = new(inner, SecretMasker.Empty, transcript, new ManualTimeProvider());

		// Act
		IOException failure = await Assert.ThrowsAsync<IOException>(() => transport.WriteAsync("show version\r", Ct).AsTask());
		_ = await transport.WaitForDataAsync(TimeSpan.FromSeconds(1), Ct);

		// Assert
		Assert.Equal("The store is busy.", failure.Message);
		Assert.Equal([Write(0, "show version\r")], transcript.Entries);
	}

	/// <summary>
	/// Verifies that the transcript is disposed before the wrapped transport, so a transport that is slow or fails to close cannot cost the recording.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_DisposesTheTranscriptBeforeTheInner()
	{
		// Arrange
		List<string> events = [];
		MemoryTranscript transcript = new() { Events = events };
		TransportDouble inner = new() { Events = events };
		RecordingTransport transport = new(inner, SecretMasker.Empty, transcript, new ManualTimeProvider());

		// Act
		await transport.DisposeAsync();

		// Assert
		Assert.Equal(["transcript", "inner"], events);
	}

	/// <summary>
	/// Verifies that a write is forwarded as it is and recorded masked, so a password typed at a login dialog never reaches the recording.
	/// </summary>
	[Fact]
	public async Task WriteAsync_OfATypedSecret_ForwardsTheTextAndRecordsItMasked()
	{
		// Arrange
		ManualTimeProvider time = new();
		MemoryTranscript transcript = new();
		TransportDouble inner = new();

		// Act
		await RecordAsync(inner, [SECRET], transcript, time, async transport =>
		{
			time.Advance(TimeSpan.FromSeconds(0.5));
			await transport.WriteAsync("show version\r", Ct);
			time.Advance(TimeSpan.FromSeconds(0.5));
			await transport.WriteAsync(SECRET + "\r", Ct);
		});

		// Assert
		Assert.Equal(["show version\r", "hunter2-password\r"], inner.Writes);
		Assert.Equal([Write(0.5, "show version\r"), Write(1, "********\r"), Close(1)], transcript.Entries);
	}

	/// <summary>
	/// Verifies that entries reach the transcript while the transport is in use, not only when it is disposed: a write is in the transcript when the call returns, and a read is in it once the transport has been waited on.
	/// </summary>
	[Fact]
	public async Task Entries_ReachTheTranscriptBeforeTheTransportIsDisposed()
	{
		// Arrange
		MemoryTranscript transcript = new();
		TransportDouble inner = new();
		await using RecordingTransport transport = new(inner, SecretMasker.Empty, transcript, new ManualTimeProvider());

		// Act
		await transport.WriteAsync("show version\r", Ct);
		int afterWrite = transcript.Entries.Count;
		inner.Enqueue("router#");
		_ = transport.ReadAvailable();
		_ = await transport.WaitForDataAsync(TimeSpan.FromSeconds(1), Ct);

		// Assert
		Assert.Equal(1, afterWrite);
		Assert.Equal([Write(0, "show version\r"), Read(0, "router#")], transcript.Entries);
	}

	/// <summary>
	/// Verifies that waiting for data is forwarded and answered by the wrapped transport.
	/// </summary>
	/// <param name="queued">Whether the wrapped transport has text to read.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task WaitForDataAsync_IsAnsweredByTheInner(bool queued)
	{
		// Arrange
		TransportDouble inner = new();
		if (queued)
		{
			inner.Enqueue("router#");
		}

		await using RecordingTransport transport = new(inner, SecretMasker.Empty, new MemoryTranscript(), new ManualTimeProvider());

		// Act
		bool available = await transport.WaitForDataAsync(TimeSpan.FromSeconds(1), Ct);

		// Assert
		Assert.Equal(queued, available);
	}

	/// <summary>
	/// Verifies that disposing records the close, disposes the transcript and the wrapped transport, and that a second disposal changes nothing.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_RecordsTheCloseOnceAndDisposesBothSides()
	{
		// Arrange
		ManualTimeProvider time = new();
		MemoryTranscript transcript = new();
		TransportDouble inner = new();
		RecordingTransport transport = new(inner, SecretMasker.Empty, transcript, time);
		time.Advance(TimeSpan.FromSeconds(4));

		// Act
		await transport.DisposeAsync();
		await transport.DisposeAsync();

		// Assert
		Assert.Equal([Close(4)], transcript.Entries);
		Assert.True(transcript.Disposed);
		Assert.Equal(1, inner.Disposals);
	}

	/// <summary>
	/// Verifies that a transcript that cannot be disposed does not keep the wrapped transport open either: it is disposed, and the failure reaches the caller.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_WhenTheTranscriptCannotBeDisposed_StillDisposesTheInner()
	{
		// Arrange
		MemoryTranscript transcript = new() { FailDisposeWith = new IOException("The store would not close.") };
		TransportDouble inner = new();
		RecordingTransport transport = new(inner, SecretMasker.Empty, transcript, new ManualTimeProvider());

		// Act
		IOException failure = await Assert.ThrowsAsync<IOException>(() => transport.DisposeAsync().AsTask());

		// Assert
		Assert.Equal("The store would not close.", failure.Message);
		Assert.Equal(1, inner.Disposals);
	}

	/// <summary>
	/// Verifies that a transcript that fails does not keep the wrapped transport open: it is disposed, the transcript is disposed, and the failure reaches the caller.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_WhenTheTranscriptFails_StillDisposesTheInner()
	{
		// Arrange
		MemoryTranscript transcript = new() { FailAppendWith = new IOException("The store is gone.") };
		TransportDouble inner = new();
		RecordingTransport transport = new(inner, SecretMasker.Empty, transcript, new ManualTimeProvider());

		// Act
		IOException failure = await Assert.ThrowsAsync<IOException>(() => transport.DisposeAsync().AsTask());

		// Assert
		Assert.Equal("The store is gone.", failure.Message);
		Assert.True(transcript.Disposed);
		Assert.Equal(1, inner.Disposals);
	}

	/// <summary>
	/// Verifies that a text in which a secret would survive masking is refused on a read, with a fixed message that does not quote the secret, that nothing of it is recorded, and that the caller gets no text: a secret that is the mask itself,
	/// or a short run of the mask character, is put back by the masking and cannot be hidden.
	/// </summary>
	/// <param name="secret">The secret.</param>
	[Theory]
	[InlineData("********")]
	[InlineData("***")]
	[InlineData("*****")]
	public async Task ReadAvailable_WhenASecretWouldSurvive_RefusesWithAFixedMessage(string secret)
	{
		// Arrange
		MemoryTranscript transcript = new();
		TransportDouble inner = new();
		string text = "login: " + secret + " ok\r\n";
		DeviceUnsupportedException? failure = null;

		// Act
		await RecordAsync(inner, [secret], transcript, new ManualTimeProvider(), async transport =>
		{
			inner.Enqueue(text);
			failure = Assert.Throws<DeviceUnsupportedException>(transport.ReadAvailable);
			await Task.CompletedTask;
		});

		// Assert
		Assert.Equal(REFUSED, failure!.Message);
		Assert.DoesNotContain(secret, failure.Message, StringComparison.Ordinal);
		Assert.Equal([Close(0)], transcript.Entries);
	}

	/// <summary>
	/// Verifies that a write in which a secret would survive masking is refused before anything is sent, with the same fixed message.
	/// </summary>
	[Fact]
	public async Task WriteAsync_WhenASecretWouldSurvive_RefusesBeforeSending()
	{
		// Arrange
		MemoryTranscript transcript = new();
		TransportDouble inner = new();
		DeviceUnsupportedException? failure = null;

		// Act
		await RecordAsync(inner, ["********"], transcript, new ManualTimeProvider(), async transport =>
		{
			failure = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => transport.WriteAsync("pass ******** end\r", Ct).AsTask());
		});

		// Assert
		Assert.Equal(REFUSED, failure!.Message);
		Assert.Empty(inner.Writes);
		Assert.Equal([Close(0)], transcript.Entries);
	}

	/// <summary>
	/// Verifies that what the transport writes through the file transcript sink is a transcript the reader reads back, entry for entry, with the header of the session, and that no byte of the file holds a configured secret.
	/// </summary>
	[Fact]
	public async Task Output_OfARecording_RoundTripsThroughTheReaderAndHoldsNoSecret()
	{
		// Arrange
		Guid id = Guid.Parse("0f1e2d3c-4b5a-6978-8796-a5b4c3d2e1f0");
		ManualTimeProvider time = new();
		FileSessionTranscriptSink sink = new(new SessionTranscriptFileOptions { Directory = _directory }, time);
		ISessionTranscript transcript = await sink.OpenAsync(new TranscriptSessionInfo { SessionId = id, DeviceType = "generic" }, Ct);
		TransportDouble inner = new();

		// Act
		await using (RecordingTransport transport = new(inner, new SecretMasker([SECRET]), transcript, time))
		{
			time.Advance(TimeSpan.FromMilliseconds(250));
			await transport.WriteAsync(SECRET + "\r", Ct);
			time.Advance(TimeSpan.FromMilliseconds(750));
			inner.Enqueue("Welcome " + SECRET + "\r\nrouter#");
			_ = transport.ReadAvailable();
			time.Advance(TimeSpan.FromMilliseconds(1000));
		}

		SessionRecording recording = await TranscriptReader.ReadSessionAsync(_directory, id, Ct);
		string raw = string.Concat(Directory.GetFiles(_directory, "*.ndjson").Select(File.ReadAllText));

		// Assert
		Assert.Equal(new TranscriptSessionInfo { SessionId = id, DeviceType = "generic", Kind = TranscriptKind.Cli }, recording.Session);
		Assert.Equal(
			[
				new TranscriptEntry(TimeSpan.FromMilliseconds(250), TranscriptDirection.Write, "********\r"),
				new TranscriptEntry(TimeSpan.FromMilliseconds(1000), TranscriptDirection.Read, "Welcome ********\r\nrouter#"),
				new TranscriptEntry(TimeSpan.FromMilliseconds(2000), TranscriptDirection.Close, null),
			],
			recording.Entries);
		Assert.False(recording.IsTruncated);
		Assert.DoesNotContain(SECRET, raw, StringComparison.Ordinal);
	}
}
