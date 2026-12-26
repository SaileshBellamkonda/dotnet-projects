// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Keys;

/// <summary>
/// How a key store reaches its files, so that a process that acts for a user can check each file as it opens it.
/// </summary>
/// <remarks>
/// <para>
/// A path is absolute. An implementation fails with <see cref="SshKeyException"/> for a file it refuses, and is safe to
/// call from several threads at once.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public interface ISshKeyFileAccess
{
	/// <summary>Opens a file for reading, after the checks of the implementation.</summary>
	/// <param name="path">The path of the file.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the content, or <see langword="null"/> when there is no file.</returns>
	ValueTask<Stream?> OpenReadAsync(string path, CancellationToken cancellationToken = default);

	/// <summary>Keeps other writers of a file waiting, and makes its folder when it is not there.</summary>
	/// <param name="path">The path of the file.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns what releases the file when disposed of.</returns>
	ValueTask<IAsyncDisposable> LockAsync(string path, CancellationToken cancellationToken = default);

	/// <summary>Puts new content in the place of a file, so that a reader sees the old content or the new, complete.</summary>
	/// <param name="path">The path of the file, whose folder exists.</param>
	/// <param name="content">The whole content.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the file holds the content.</returns>
	ValueTask ReplaceAsync(string path, ReadOnlyMemory<byte> content, CancellationToken cancellationToken = default);
}
