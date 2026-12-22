// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Recording;

/// <summary>
/// Plays the output of a recording again, with its delays.
/// </summary>
/// <remarks>
/// <para>
/// The bytes come out as they were recorded, control sequences included, so they are only for a terminal that the reader
/// of the recording chose.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public static class SshRecordingPlayer
{
	/// <summary>Writes the output frames to <paramref name="output"/>, each at its offset from the start.</summary>
	/// <param name="parts">The parts in order, each positioned at its start.</param>
	/// <param name="output">Where the output goes; it stays open.</param>
	/// <param name="timeProvider">The clock of the delays; the system clock when <see langword="null"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that completes when the last frame has been written.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="parts"/> or <paramref name="output"/> is <see langword="null"/>.</exception>
	/// <exception cref="SshRecordingException">Thrown where reading the recording fails.</exception>
	public static Task PlayAsync(IReadOnlyList<Stream> parts, Stream output, TimeProvider? timeProvider = null, CancellationToken cancellationToken = default) =>
		throw new NotImplementedException();
}
