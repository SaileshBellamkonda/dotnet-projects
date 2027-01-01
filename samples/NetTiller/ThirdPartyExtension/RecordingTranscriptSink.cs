// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Sample;

/// <summary>
/// A transcript sink that keeps every session in memory: the smallest sink that follows the contract of <see cref="ISessionTranscriptSink"/>, which a host adds with
/// <see cref="SampleScopeBuilderExtensions.AddSampleTranscriptSink"/>.
/// </summary>
/// <remarks>
/// <para>
/// A sink is a singleton and opens one <see cref="RecordedTranscript"/> per session. This one cannot fail (memory is its store) and never blocks, so the rules of the contract about a failing or slow store do not arise. The
/// host or the test that adds the sink holds the instance, which is how it reads back what a session wrote and read.
/// </para>
/// </remarks>
public sealed class RecordingTranscriptSink : ISessionTranscriptSink
{
	private readonly Lock _sync = new();

	private readonly List<RecordedTranscript> _sessions = [];

	/// <summary>Gets the transcripts opened so far.</summary>
	/// <value>A copy of the list, in the order the sessions opened their transcripts.</value>
	public IReadOnlyList<RecordedTranscript> Sessions
	{
		get
		{
			lock (_sync)
			{
				return [.. _sessions];
			}
		}
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException"><paramref name="session"/> is <see langword="null"/>.</exception>
	public ValueTask<ISessionTranscript> OpenAsync(TranscriptSessionInfo session, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(session);

		RecordedTranscript transcript = new(session);
		lock (_sync)
		{
			_sessions.Add(transcript);
		}

		return ValueTask.FromResult<ISessionTranscript>(transcript);
	}
}
