// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Telemetry;

/// <summary>
/// Tests of <see cref="TextWriterSessionTranscript"/>: the plain text view of a transcript that <see cref="DeviceConnectionOptions.TranscriptWriter"/> receives.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TextWriterSessionTranscriptTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static TranscriptSessionInfo Session => new() { SessionId = Guid.CreateVersion7(), DeviceType = "generic" };

	/// <summary>
	/// Verifies that the writer receives the text of the read and write entries in order, and nothing else.
	/// </summary>
	[Fact]
	public async Task AppendAsync_WritesTheTextOfReadsAndWritesOnly()
	{
		// Arrange
		using StringWriter writer = new();
		TextWriterSessionTranscriptSink sink = new(writer, disposeWriter: false);
		await using ISessionTranscript transcript = await sink.OpenAsync(Session, Ct);

		// Act
		await transcript.AppendAsync(new TranscriptEntry(TimeSpan.Zero, TranscriptDirection.Read, "router# "), Ct);
		await transcript.AppendAsync(new TranscriptEntry(TimeSpan.Zero, TranscriptDirection.Write, "show clock\n"), Ct);
		await transcript.AppendAsync(new TranscriptEntry(TimeSpan.Zero, TranscriptDirection.Error, "DeviceReadTimeoutException"), Ct);
		await transcript.AppendAsync(new TranscriptEntry(TimeSpan.Zero, TranscriptDirection.Close, null), Ct);
		await transcript.AppendAsync(new TranscriptEntry(TimeSpan.Zero, TranscriptDirection.Read, null), Ct);

		// Assert
		Assert.Equal("router# show clock\n", writer.ToString());
		Assert.False(((ISessionTranscriptFaults)transcript).IsFaulted);
	}

	/// <summary>
	/// Verifies that the transcript disposes the writer only when told to.
	/// </summary>
	/// <param name="disposeWriter">Whether the transcript owns the writer.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task DisposeAsync_DisposesTheWriterOnlyWhenItOwnsIt(bool disposeWriter)
	{
		// Arrange
		TrackingWriter writer = new();
		TextWriterSessionTranscriptSink sink = new(writer, disposeWriter);
		ISessionTranscript transcript = await sink.OpenAsync(Session, Ct);

		// Act
		await transcript.DisposeAsync();

		// Assert
		Assert.Equal(disposeWriter, writer.WasDisposed);
		if (!disposeWriter)
		{
			await writer.DisposeAsync();
		}
	}

	/// <summary>
	/// Verifies that a writer that fails stops the transcript and says so, instead of throwing.
	/// </summary>
	[Fact]
	public async Task AppendAsync_WhenTheWriterFails_ReportsAFaultAndKeepsNothingMore()
	{
		// Arrange
		FailingWriter writer = new();
		TextWriterSessionTranscriptSink sink = new(writer, disposeWriter: false);
		await using ISessionTranscript transcript = await sink.OpenAsync(Session, Ct);

		// Act
		await transcript.AppendAsync(new TranscriptEntry(TimeSpan.Zero, TranscriptDirection.Read, "one"), Ct);
		await transcript.AppendAsync(new TranscriptEntry(TimeSpan.Zero, TranscriptDirection.Read, "two"), Ct);

		// Assert
		Assert.True(((ISessionTranscriptFaults)transcript).IsFaulted);
		Assert.Equal(1, writer.Attempts);
	}

	/// <summary>
	/// Verifies that a writer that fails when it is disposed makes the transcript report a fault, not throw.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_WhenTheWriterFailsToDispose_ReportsAFault()
	{
		// Arrange
		FailingWriter writer = new();
		TextWriterSessionTranscriptSink sink = new(writer, disposeWriter: true);
		ISessionTranscript transcript = await sink.OpenAsync(Session, Ct);

		// Act
		await transcript.DisposeAsync();

		// Assert
		Assert.True(((ISessionTranscriptFaults)transcript).IsFaulted);
	}

	private sealed class TrackingWriter : StringWriter
	{
		public bool WasDisposed { get; private set; }

		protected override void Dispose(bool disposing)
		{
			WasDisposed = true;
			base.Dispose(disposing);
		}
	}

	private sealed class FailingWriter : TextWriter
	{
		public int Attempts { get; private set; }

		public override Encoding Encoding => Encoding.UTF8;

		public override Task WriteAsync(ReadOnlyMemory<char> buffer, CancellationToken cancellationToken = default)
		{
			Attempts++;
			throw new IOException("the stream is closed");
		}

		public override async ValueTask DisposeAsync()
		{
			await base.DisposeAsync();
			throw new IOException("the stream is closed");
		}
	}
}
