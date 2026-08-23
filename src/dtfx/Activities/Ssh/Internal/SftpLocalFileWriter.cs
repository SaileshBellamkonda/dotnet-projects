// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DTFx.Activities.Ssh.Internal;

/// <summary>
/// Writes a downloaded SFTP file to the worker's filesystem without ever leaving a partial file behind.
/// </summary>
/// <remarks>
/// The content is first written to a uniquely named temporary file in the target's own directory, so the final move
/// never crosses a volume, and only moved over the target after the transfer completed. A failed transfer therefore
/// leaves an existing target untouched and removes its temporary file.
/// </remarks>
internal static class SftpLocalFileWriter
{
	private const int STREAM_BUFFER_SIZE = 81_920;

	/// <summary>Streams a download into a temporary file and moves it to <paramref name="targetPath"/> once it succeeded.</summary>
	/// <param name="targetPath">The resolved, allowed local path.</param>
	/// <param name="overwrite">Whether an existing file may be replaced.</param>
	/// <param name="download">The transfer, which writes the remote content to the stream it is given.</param>
	/// <returns>The number of bytes written.</returns>
	/// <exception cref="IOException">
	/// Thrown when <paramref name="overwrite"/> is <see langword="false"/> and <paramref name="targetPath"/> already
	/// exists, or when the file cannot be written or moved.
	/// </exception>
	public static async Task<long> WriteAsync(string targetPath, bool overwrite, Func<Stream, Task> download)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(targetPath);
		ArgumentNullException.ThrowIfNull(download);

		if (!overwrite && File.Exists(targetPath))
		{
			throw new IOException($"The file '{targetPath}' already exists.");
		}

		string directory = Path.GetDirectoryName(Path.GetFullPath(targetPath))
			?? throw new ArgumentException("The target path has no parent directory.", nameof(targetPath));
		string temporaryPath = Path.Combine(directory, $"{Path.GetFileName(targetPath)}.{Guid.NewGuid():N}.tmp");

		try
		{
			long byteCount;
			FileStream temporary = new(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, STREAM_BUFFER_SIZE, useAsync: true);
			await using (temporary.ConfigureAwait(false))
			{
				await download(temporary).ConfigureAwait(false);
				await temporary.FlushAsync().ConfigureAwait(false);
				byteCount = temporary.Length;
			}

			// With overwrite off the move itself refuses an existing target, which also closes the window between
			// the early check above and this point.
			File.Move(temporaryPath, targetPath, overwrite);
			return byteCount;
		}
		catch
		{
			TryDelete(temporaryPath);
			throw;
		}
	}

	private static void TryDelete(string path)
	{
		try
		{
			File.Delete(path);
		}
		catch (IOException)
		{
			// Best effort: the original failure is the one worth reporting.
		}
		catch (UnauthorizedAccessException)
		{
			// Best effort: the original failure is the one worth reporting.
		}
	}
}
