// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Recording;

/// <summary>
/// Where the parts of recordings are kept.
/// </summary>
/// <remarks>
/// <para>
/// A part is created once and only appended to. An instance is safe to use from several threads at once; a single stream
/// is used by one caller at a time.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public interface ISshRecordingStorage
{
	/// <summary>Checks, when the server starts, that parts can be written.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the storage is ready.</returns>
	/// <exception cref="SshRecordingException">Thrown when parts cannot be written; the message names the place.</exception>
	ValueTask VerifyAsync(CancellationToken cancellationToken = default);

	/// <summary>Creates a new part that only the service account can read or write.</summary>
	/// <param name="name">A file name without folders, made by the recorder from no text of the peer.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns a stream to append to, which the caller disposes.</returns>
	ValueTask<Stream> CreatePartAsync(string name, CancellationToken cancellationToken = default);

	/// <summary>Lists the parts that are kept.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>An <see cref="IAsyncEnumerable{T}"/> of part names, in no particular order.</returns>
	IAsyncEnumerable<string> ListPartsAsync(CancellationToken cancellationToken = default);

	/// <summary>Opens a part for reading.</summary>
	/// <param name="name">A name from <see cref="ListPartsAsync"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns a stream, which the caller disposes.</returns>
	ValueTask<Stream> OpenPartAsync(string name, CancellationToken cancellationToken = default);

	/// <summary>Removes a part, for retention.</summary>
	/// <param name="name">A name from <see cref="ListPartsAsync"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when it is removed.</returns>
	ValueTask DeletePartAsync(string name, CancellationToken cancellationToken = default);
}
