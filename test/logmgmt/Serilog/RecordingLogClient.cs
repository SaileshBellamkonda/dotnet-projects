// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using WireLogEntry = GoldBull.Core.Logging.LogEntry;

namespace GoldBull.LogMgmt;

/// <summary>
/// A <see cref="GoldBull.Core.Logging.Log.LogClient"/> that answers <c>Stream</c> calls in memory and records what was
/// streamed, so the sink can be exercised without a server or a channel.
/// </summary>
internal sealed class RecordingLogClient : GoldBull.Core.Logging.Log.LogClient
{
	/// <summary>Gets the writer that received the entries of the most recent <c>Stream</c> call, or <see langword="null"/> when none was made.</summary>
	public RecordingClientStreamWriter<WireLogEntry>? LastWriter { get; private set; }

	/// <summary>Gets the number of <c>Stream</c> calls made.</summary>
	public int StreamCallCount { get; private set; }

	/// <summary>Gets the options of the most recent <c>Stream</c> call.</summary>
	public CallOptions LastOptions { get; private set; }

	/// <inheritdoc/>
	public override AsyncClientStreamingCall<WireLogEntry, Empty> Stream(CallOptions options)
	{
		LastOptions = options;
		StreamCallCount++;
		RecordingClientStreamWriter<WireLogEntry> writer = new();
		LastWriter = writer;
		return new AsyncClientStreamingCall<WireLogEntry, Empty>(
			writer,
			Task.FromResult(new Empty()),
			Task.FromResult(new Metadata()),
			() => Status.DefaultSuccess,
			() => [],
			() => { });
	}
}
