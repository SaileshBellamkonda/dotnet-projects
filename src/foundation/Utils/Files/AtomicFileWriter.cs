// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Utils.Files;

/// <summary>Writes a file without ever leaving a partial one behind.</summary>
/// <remarks>
/// The content goes into a new file with a unique name in the directory of the target, so the final move never crosses a
/// volume. The target changes only after the write succeeded; a failed or canceled write leaves it as it was and removes
/// the temporary file. The new file gets the default permissions, also when it replaces a file, and a link at the target
/// path is replaced, not followed.
/// </remarks>
public static class AtomicFileWriter
{
	private const int STREAM_BUFFER_SIZE = 81_920;

	/// <summary>Writes to a temporary file and moves it to <paramref name="targetPath"/> once the write succeeded.</summary>
	/// <param name="targetPath">The file to create or replace. Its directory has to exist.</param>
	/// <param name="overwrite">Whether an existing file may be replaced.</param>
	/// <param name="write">Writes the content to the stream it is given.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the number of bytes written.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="targetPath"/> or <paramref name="write"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when <paramref name="targetPath"/> is empty, white space or a root directory.</exception>
	/// <exception cref="IOException">
	/// Thrown when <paramref name="overwrite"/> is <see langword="false"/> and the target exists, or when the file cannot be
	/// written or moved.
	/// </exception>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
	public static async Task<long> WriteAsync(string targetPath, bool overwrite, Func<Stream, CancellationToken, Task> write, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(targetPath);
		ArgumentNullException.ThrowIfNull(write);
		cancellationToken.ThrowIfCancellationRequested();

		if (!overwrite && File.Exists(targetPath))
		{
			throw new IOException($"The file '{targetPath}' already exists.");
		}

		string fullPath = Path.GetFullPath(targetPath);
		string directory = Path.GetDirectoryName(fullPath)
			?? throw new ArgumentException("The target path has no parent directory.", nameof(targetPath));
		string temporaryPath = Path.Join(directory, $"{Path.GetFileName(fullPath)}.{Guid.NewGuid():N}.tmp");

		try
		{
			long byteCount;
			FileStream temporary = new(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, STREAM_BUFFER_SIZE, useAsync: true);
			await using (temporary.ConfigureAwait(false))
			{
				await write(temporary, cancellationToken).ConfigureAwait(false);
				await temporary.FlushAsync(cancellationToken).ConfigureAwait(false);
				byteCount = temporary.Length;
			}

			// Without overwrite the move itself refuses a target that appeared since the check above.
			File.Move(temporaryPath, fullPath, overwrite);
			return byteCount;
		}
		catch
		{
			TryDelete(temporaryPath);
			throw;
		}
	}

	// A failure here must not replace the failure that led to the clean-up.
	private static void TryDelete(string path)
	{
		try
		{
			File.Delete(path);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
		}
	}
}
