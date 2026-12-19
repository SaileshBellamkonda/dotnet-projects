// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Governance;

namespace GoldBull.NetTiller.Core.Telemetry;

/// <summary>
/// The transcript of <see cref="TextWriterSessionTranscriptSink"/>: the plain text of what a session wrote and read, the way <see cref="DeviceConnectionOptions.TranscriptWriter"/> has always received it.
/// </summary>
/// <remarks>
/// <para>
/// The writer receives the text of the read and write entries in the order they happened, exactly as the session scrubbed them, and nothing else: the close and error entries have no place in a plain text log.
/// An entry that has a correlation or an operation name (a typed message) is written with <c>[operation correlation]</c> in front and a line break after it.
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
			string text = Label(entry) is { } label ? $"{label} {entry.Text}\n" : entry.Text;
			await writer.WriteAsync(text.AsMemory(), cancellationToken).ConfigureAwait(false);
			await writer.FlushAsync(cancellationToken).ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is IOException or ObjectDisposedException or InvalidOperationException or NotSupportedException)
		{
			_faulted = true;
		}
	}

	/// <inheritdoc/>
	// "[operation correlation]" for an entry of a typed message, or null for the text of a command line, which is written as it is.
	private static string? Label(TranscriptEntry entry)
	{
		string? operation = OperationNames.IsValid(entry.Operation) ? entry.Operation : null;
		string? correlation = TranscriptNdjson.BoundCorrelation(entry.Correlation);
		return operation is null && correlation is null ? null : $"[{string.Join(' ', new[] { operation, correlation }.Where(static part => part is not null))}]";
	}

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
