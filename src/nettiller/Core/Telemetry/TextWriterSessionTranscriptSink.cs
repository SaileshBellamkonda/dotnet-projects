// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Telemetry;

/// <summary>
/// A transcript sink over a <see cref="TextWriter"/>: what <see cref="DeviceConnectionOptions.TranscriptWriter"/> is turned into when a session opens its transcript.
/// </summary>
/// <remarks>
/// <para>See <see cref="TextWriterSessionTranscript"/> for what the writer receives. The sink serves one session: the writer is the writer of that session.</para>
/// </remarks>
/// <param name="writer">The writer that receives the text.</param>
/// <param name="disposeWriter">Whether the transcript disposes <paramref name="writer"/> when it is disposed.</param>
internal sealed class TextWriterSessionTranscriptSink(TextWriter writer, bool disposeWriter) : ISessionTranscriptSink
{
	/// <inheritdoc/>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The caller owns the transcript and disposes it when the session ends.")]
	public ValueTask<ISessionTranscript> OpenAsync(TranscriptSessionInfo session, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult<ISessionTranscript>(new TextWriterSessionTranscript(writer, disposeWriter));
}
