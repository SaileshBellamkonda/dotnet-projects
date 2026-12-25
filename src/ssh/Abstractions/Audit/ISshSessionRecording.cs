// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Audit;

/// <summary>
/// The recording of one session.
/// </summary>
/// <remarks>
/// <para>
/// The caller awaits each call before it passes the data on, so slow storage holds the program back and nothing is
/// left out. A call that throws ends the session; a recorder that was configured to continue without recording returns
/// instead. Disposing completes the recording.
/// </para>
/// <para>
/// The members can be called from several threads at once; the recording keeps the calls in the order they arrive and
/// takes their times itself. Data is valid until the returned task completes.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public interface ISshSessionRecording : IAsyncDisposable
{
	/// <summary>Gets a value that indicates whether input is recorded too.</summary>
	/// <value>
	/// <see langword="false"/> unless input recording was asked for, since input can hold passwords. The caller calls
	/// <see cref="WriteInputAsync"/> only when it is <see langword="true"/>.
	/// </value>
	bool RecordsInput { get; }

	/// <summary>Gets a value that indicates whether input typed while the terminal does not echo is recorded too.</summary>
	/// <value>
	/// <see langword="false"/> unless asked for. What is typed without echo is mostly a password, so while the program
	/// says that echo is off, the caller passes input to <see cref="WriteInputAsync"/> only when this is
	/// <see langword="true"/>. It counts only with <see cref="RecordsInput"/>.
	/// </value>
	bool RecordsUnechoedInput { get; }

	/// <summary>Records data the session put out.</summary>
	/// <param name="data">The bytes.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the data is taken.</returns>
	ValueTask WriteOutputAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default);

	/// <summary>Records data typed into the session.</summary>
	/// <param name="data">
	/// The bytes. The side that sends an answer marked secret does not record it. The receiving side knows of a secret
	/// only that the program turned echo off for it.
	/// </param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the data is taken.</returns>
	ValueTask WriteInputAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default);

	/// <summary>Records a new terminal size.</summary>
	/// <param name="columns">The width in characters.</param>
	/// <param name="rows">The height in characters.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the size is taken.</returns>
	ValueTask WriteResizeAsync(uint columns, uint rows, CancellationToken cancellationToken = default);

	/// <summary>Records the exit status of the program.</summary>
	/// <param name="exitStatus">The status.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the status is taken.</returns>
	ValueTask WriteExitStatusAsync(uint exitStatus, CancellationToken cancellationToken = default);

	/// <summary>Records that a signal ended the program.</summary>
	/// <param name="signalName">The signal name without the <c>SIG</c> prefix, or <c>name@domain</c>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the signal is taken.</returns>
	ValueTask WriteExitSignalAsync(string signalName, CancellationToken cancellationToken = default);
}
