// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// Matches the text that a session writes against the writes of a recording as one stream, in strict or in tolerant mode, and releases the reads of each recorded write once the session has written it.
/// </summary>
/// <remarks>
/// The written text is appended to a stream and compared with the text of the recorded writes from the point where the last comparison stopped: it has to be a prefix of the recorded text, and it may be cut into calls anywhere, also in the middle of an escape sequence (the incomplete end is
/// held out of the comparison until the next call completes it). A recorded write is complete when the compared text reaches the end of it. One thing may not be cut: a secret. Each call is masked on its own, as the recorder masks each write on its own, so a secret that is written in two calls is
/// masked in neither and is not the mask that the recording holds; such a write is a mismatch.
/// </remarks>
/// <param name="mode">The mode: <see cref="ReplayMode.Strict"/> or <see cref="ReplayMode.Tolerant"/>.</param>
/// <param name="expected">The compared text of all the recorded writes.</param>
/// <param name="marks">The ends of the recorded writes in <paramref name="expected"/>, with the reads that follow each, in the recorded order.</param>
/// <param name="masker">The masker that the text of a diff is masked with.</param>
internal sealed class StreamReplayMatcher(ReplayMode mode, string expected, IReadOnlyList<ReplayMark> marks, SecretMasker masker) : IReplayMatcher
{
	private readonly StreamText _actual = new(tolerant: mode == ReplayMode.Tolerant);

	private int _verified;

	private int _nextMark;

	/// <inheritdoc/>
	public void Accept(string text, int writesAccepted, List<ReplayEvent> released)
	{
		_actual.Append(text);

		int difference = FirstDifference();
		if (difference >= 0)
		{
			throw new ReplayMismatchException(ReplayDiff.Stream(mode, expected, string.Concat(_actual.Settled, _actual.Tail), difference, writesAccepted, masker)) { Mode = mode };
		}

		int length = _actual.Length;
		while (_nextMark < marks.Count && marks[_nextMark].End <= length)
		{
			released.AddRange(marks[_nextMark].Events);
			_nextMark++;
		}
	}

	// The position of the first character of the compared text that the recording does not have there, or -1 when the compared text is a prefix of the recorded text. The settled text is compared once; the tail, which can still change, every time.
	private int FirstDifference()
	{
		ReadOnlySpan<char> settled = _actual.Settled;
		int common = settled[_verified..].CommonPrefixLength(expected.AsSpan(_verified));
		if (common < settled.Length - _verified)
		{
			return _verified + common;
		}

		_verified = settled.Length;
		string tail = _actual.Tail;
		int tailCommon = tail.AsSpan().CommonPrefixLength(expected.AsSpan(_verified));
		return tailCommon < tail.Length ? _verified + tailCommon : -1;
	}
}
