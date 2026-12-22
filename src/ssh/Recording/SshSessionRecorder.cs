// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Recording;

/// <summary>
/// Records sessions in the format of <see cref="SshRecordingFormat"/>.
/// </summary>
/// <remarks>
/// <para>
/// A write waits for the storage, so a slow storage holds the session back through the flow control of its channel
/// instead of growing a queue. A recording that is disposed gets its end frame. Recording ids and part names are made by
/// the recorder; no text from the peer is used in them.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshSessionRecorder : ISshSessionRecorder
{
	/// <summary>Initializes a new instance of the <see cref="SshSessionRecorder"/> class.</summary>
	/// <param name="options">The settings; they are copied.</param>
	/// <param name="audit">Receives the event when recording stops and sessions go on unrecorded.</param>
	/// <param name="timeProvider">The clock of the frames and of retention; the system clock when <see langword="null"/>.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="options"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when the settings are turned on and cannot work.</exception>
	public SshSessionRecorder(SshRecordingOptions options, ISshAuditSink? audit = null, TimeProvider? timeProvider = null) =>
		throw new NotImplementedException();

	/// <inheritdoc/>
	/// <returns>
	/// A <see cref="ValueTask{TResult}"/> that returns the recording, or <see langword="null"/> when recording is off, or
	/// when the storage fails and sessions go on unrecorded.
	/// </returns>
	/// <exception cref="SshRecordingException">Thrown when the storage fails and sessions do not go on unrecorded.</exception>
	public ValueTask<ISshSessionRecording?> StartAsync(SshRecordingContext context, CancellationToken cancellationToken = default) =>
		throw new NotImplementedException();

	/// <summary>Removes the recordings older than the retention, all parts of each together.</summary>
	/// <remarks>The age of a recording is counted from its last frame. Nothing is removed without a retention.</remarks>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the number of recordings removed.</returns>
	public ValueTask<int> ApplyRetentionAsync(CancellationToken cancellationToken = default) => throw new NotImplementedException();
}
