// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Recording;

/// <summary>
/// Reads recordings and verifies their chain.
/// </summary>
/// <remarks>
/// <para>
/// A frame is returned only after its hash is verified. No buffer is made for a length before the length is checked
/// against what the stream holds and the largest frame the recorder writes.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public static class SshRecordingReader
{
	/// <summary>Reads and verifies the header of a part.</summary>
	/// <param name="part">The part, positioned at its start.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the header.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="part"/> is <see langword="null"/>.</exception>
	/// <exception cref="SshRecordingException">Thrown when the header cannot be verified or the version is unknown.</exception>
	public static ValueTask<SshRecordingHeader> ReadHeaderAsync(Stream part, CancellationToken cancellationToken = default) =>
		throw new NotImplementedException();

	/// <summary>Reads the frames of a recording, part after part.</summary>
	/// <param name="parts">The parts in order, each positioned at its start.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>An <see cref="IAsyncEnumerable{T}"/> of the frames before the end frame, in order.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="parts"/> is <see langword="null"/>.</exception>
	/// <exception cref="SshRecordingException">
	/// Thrown while enumerating, after the frames before it have been returned, at the first position that cannot be
	/// verified, or at the end of a recording without its end frame. An unknown version is refused before any frame.
	/// </exception>
	public static IAsyncEnumerable<SshRecordingFrame> ReadAsync(IReadOnlyList<Stream> parts, CancellationToken cancellationToken = default) =>
		throw new NotImplementedException();
}
