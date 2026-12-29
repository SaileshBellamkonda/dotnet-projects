// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Audit;

/// <summary>
/// Records terminal sessions.
/// </summary>
/// <remarks>
/// <para>
/// Sessions are recorded only when a recorder is configured. An instance is safe to use from several threads at once.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public interface ISshSessionRecorder
{
	/// <summary>Starts the recording of a session, before its first output.</summary>
	/// <param name="context">The session.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="ValueTask{TResult}"/> that returns the recording, which the caller owns and disposes when the session
	/// ends, or <see langword="null"/> to let the session run unrecorded. An exception refuses the session, so a recorder
	/// that cannot write throws unless it was configured to let sessions run unrecorded.
	/// </returns>
	ValueTask<ISshSessionRecording?> StartAsync(SshRecordingContext context, CancellationToken cancellationToken = default);
}
