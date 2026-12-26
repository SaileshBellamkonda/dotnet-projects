#nullable enable

using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace GoldBull.Berth.Runtimes.Wsl;

/// <summary>
/// A lock between processes, held by keeping a file open without sharing it.
/// </summary>
/// <remarks>The system releases it when its process ends, however it ends.</remarks>
internal static class WslFileLock
{
	private static readonly TimeSpan RetryInterval = TimeSpan.FromMilliseconds(100);

	/// <summary>
	/// Waits for the lock.
	/// </summary>
	/// <param name="path">The lock file; its folder is created.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken" /> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}" /> that returns the held file; disposing it releases the lock.</returns>
	public static async Task<IDisposable> AcquireAsync(string path, CancellationToken cancellationToken = default)
	{
		_ = Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);

		while (true)
		{
			cancellationToken.ThrowIfCancellationRequested();

			try
			{
				return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
			}
			catch (IOException)
			{
				await Task.Delay(RetryInterval, cancellationToken)
					.ConfigureAwait(false);
			}
		}
	}
}
