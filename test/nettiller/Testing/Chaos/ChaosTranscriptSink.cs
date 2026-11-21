// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing.Chaos;

/// <summary>
/// A transcript sink that keeps the transcript of every session in memory, so a scenario reads exactly what the engine handed to the store after it scrubbed it.
/// </summary>
internal sealed class ChaosTranscriptSink : ISessionTranscriptSink
{
	private readonly Lock _sync = new();

	private readonly List<MemoryTranscript> _transcripts = [];

	/// <summary>Gets the transcripts that were opened, in the order the sessions opened them.</summary>
	/// <value>One transcript for each session so far.</value>
	internal IReadOnlyList<MemoryTranscript> Transcripts
	{
		get
		{
			lock (_sync)
			{
				return [.. _transcripts];
			}
		}
	}

	/// <inheritdoc/>
	public ValueTask<ISessionTranscript> OpenAsync(TranscriptSessionInfo session, CancellationToken cancellationToken = default)
	{
		MemoryTranscript transcript = new();
		lock (_sync)
		{
			_transcripts.Add(transcript);
		}

		return ValueTask.FromResult<ISessionTranscript>(transcript);
	}
}
