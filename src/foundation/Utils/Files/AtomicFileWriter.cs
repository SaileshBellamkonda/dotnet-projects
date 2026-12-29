// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.Versioning;

namespace GoldBull.Utils.Files;

/// <summary>Writes a file without ever leaving a partial one behind.</summary>
/// <remarks>
/// <para>
/// The content goes into a new file with a unique name in the directory of the target, so the final move never crosses a
/// volume. The target changes only after the write succeeded; a failed or canceled write leaves it as it was and removes
/// the temporary file. A link at the target path is replaced, not followed.
/// </para>
/// <para>
/// On Unix only the owner can read or write the temporary file. The finished file gets the permissions that any new file
/// gets in that directory, also when it replaces a file, unless the caller chooses others.
/// </para>
/// </remarks>
public static class AtomicFileWriter
{
	private const int STREAM_BUFFER_SIZE = 81_920;

	private const UnixFileMode WRITING_MODE = UnixFileMode.UserRead | UnixFileMode.UserWrite;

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
	public static Task<long> WriteAsync(string targetPath, bool overwrite, Func<Stream, CancellationToken, Task> write, CancellationToken cancellationToken = default)
		=> WriteCoreAsync(targetPath, overwrite, permissions: null, write, cancellationToken);

	/// <summary>Writes a file as the other overload does, and gives the finished file chosen Unix permissions.</summary>
	/// <param name="targetPath">The file to create or replace. Its directory has to exist.</param>
	/// <param name="overwrite">Whether an existing file may be replaced.</param>
	/// <param name="permissions">
	/// Gets the permissions that a new file gets in that directory and returns those of the finished file. They are set once
	/// the content is written. It is not called on Windows.
	/// </param>
	/// <param name="write">Writes the content to the stream it is given.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the number of bytes written.</returns>
	/// <exception cref="ArgumentNullException">
	/// Thrown when <paramref name="targetPath"/>, <paramref name="permissions"/> or <paramref name="write"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException">Thrown when <paramref name="targetPath"/> is empty, white space or a root directory.</exception>
	/// <exception cref="IOException">
	/// Thrown when <paramref name="overwrite"/> is <see langword="false"/> and the target exists, or when the file cannot be
	/// written or moved.
	/// </exception>
	/// <exception cref="UnauthorizedAccessException">Thrown when the file may not be written or its permissions may not be set.</exception>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
	public static Task<long> WriteAsync(
		string targetPath,
		bool overwrite,
		Func<UnixFileMode, UnixFileMode> permissions,
		Func<Stream, CancellationToken, Task> write,
		CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(permissions);
		return WriteCoreAsync(targetPath, overwrite, permissions, write, cancellationToken);
	}

	private static async Task<long> WriteCoreAsync(
		string targetPath,
		bool overwrite,
		Func<UnixFileMode, UnixFileMode>? permissions,
		Func<Stream, CancellationToken, Task> write,
		CancellationToken cancellationToken)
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

		FileStreamOptions creation = new()
		{
			Mode = FileMode.CreateNew,
			Access = FileAccess.Write,
			Share = FileShare.None,
			BufferSize = STREAM_BUFFER_SIZE,
			Options = FileOptions.Asynchronous,
		};

		try
		{
			UnixFileMode newFileMode = default;
			if (!OperatingSystem.IsWindows())
			{
				newFileMode = NewFileMode(temporaryPath);
				creation.UnixCreateMode = WRITING_MODE;
			}

			long byteCount;
			FileStream temporary = new(temporaryPath, creation);
			await using (temporary.ConfigureAwait(false))
			{
				await write(temporary, cancellationToken).ConfigureAwait(false);
				await temporary.FlushAsync(cancellationToken).ConfigureAwait(false);
				byteCount = temporary.Length;

				if (!OperatingSystem.IsWindows())
				{
					SetMode(temporary, permissions?.Invoke(newFileMode) ?? newFileMode);
				}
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

	// What a new file gets here depends on the umask and the directory, so an empty one is made to see it, and removed again
	[UnsupportedOSPlatform("windows")]
	private static UnixFileMode NewFileMode(string path)
	{
		using FileStream probe = new(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, bufferSize: 0, FileOptions.DeleteOnClose);
		return File.GetUnixFileMode(probe.SafeFileHandle);
	}

	// Some mounts refuse any change of permissions, so one is made only where it is needed
	[UnsupportedOSPlatform("windows")]
	private static void SetMode(FileStream file, UnixFileMode mode)
	{
		if (File.GetUnixFileMode(file.SafeFileHandle) != mode)
		{
			File.SetUnixFileMode(file.SafeFileHandle, mode);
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
