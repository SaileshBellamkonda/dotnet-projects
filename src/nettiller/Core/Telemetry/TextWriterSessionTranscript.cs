// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Telemetry;

/// <summary>
/// The transcript of <see cref="TextWriterSessionTranscriptSink"/>: the plain text of what a session wrote and read, the way <see cref="DeviceConnectionOptions.TranscriptWriter"/> has always received it.
/// </summary>
/// <remarks>
/// <para>
/// The writer receives the text of the read and write entries in the order they happened, exactly as the session scrubbed them, and nothing else: the close and error entries have no place in a plain text log.
/// The writer is flushed after every entry, so a log that is read while the session runs is current. The writer belongs to the caller; it is disposed with the transcript only when told to.
/// A failure of the writer (a closed or full stream) stops the transcript and is reported through <see cref="ISessionTranscriptFaults"/>.
/// </para>
/// </remarks>
/// <param name="writer">The writer that receives the text.</param>
/// <param name="disposeWriter">Whether the transcript disposes <paramref name="writer"/> when it is disposed.</param>
internal sealed class TextWriterSessionTranscript(TextWriter writer, bool disposeWriter) : ISessionTranscript, ISessionTranscriptFaults
{
	private volatile bool _faulted;

	/// <inheritdoc/>
	public bool IsFaulted => _faulted;

	/// <inheritdoc/>
	public async ValueTask AppendAsync(TranscriptEntry entry, CancellationToken cancellationToken = default)
	{
		if (_faulted || entry.Direction is not (TranscriptDirection.Read or TranscriptDirection.Write) || string.IsNullOrEmpty(entry.Text))
		{
			return;
		}

		try
		{
			await writer.WriteAsync(entry.Text.AsMemory(), cancellationToken).ConfigureAwait(false);
			await writer.FlushAsync(cancellationToken).ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is IOException or ObjectDisposedException or InvalidOperationException or NotSupportedException)
		{
			_faulted = true;
		}
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		if (!disposeWriter)
		{
			return;
		}

		try
		{
			await writer.DisposeAsync().ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is IOException or ObjectDisposedException or InvalidOperationException)
		{
			_faulted = true;
		}
	}
}
