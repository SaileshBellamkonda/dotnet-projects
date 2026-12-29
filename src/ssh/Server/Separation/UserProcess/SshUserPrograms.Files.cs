// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

using GoldBull.Ssh.Server.Accounts;

namespace GoldBull.Ssh.Server.Separation.UserProcess;

// The file operations of the connection, which the same process of the account carries out. What it answers is taken as
// hostile. Specification: none (GoldBull design).
internal sealed partial class SshUserPrograms
{
	// One operation reads or writes one block at most, so a process that takes longer is stopped or stuck.
	private static readonly TimeSpan FileTime = TimeSpan.FromSeconds(60);

	private readonly ConcurrentDictionary<uint, TaskCompletionSource<ReadOnlyMemory<byte>>> _files = new();
	private uint _asked;

	/// <summary>Has the process of the account carry out a file operation.</summary>
	/// <param name="operation">The operation.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns what the process says it gave.</returns>
	/// <exception cref="IOException">Thrown when there is no process of the account to carry it out.</exception>
	public async ValueTask<ReadOnlyMemory<byte>> FilesAsync(ReadOnlyMemory<byte> operation, CancellationToken cancellationToken = default)
	{
		SshUserLink link = await ConnectAsync(cancellationToken).ConfigureAwait(false);
		uint id = Interlocked.Increment(ref _asked);
		TaskCompletionSource<ReadOnlyMemory<byte>> answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
		_files[id] = answer;

		try
		{
			if (_over)
			{
				throw Gone();
			}

			await link.SendDataAsync(SshUserFrame.Files, id, operation.Span).ConfigureAwait(false);

			return await answer.Task.WaitAsync(FileTime, cancellationToken).ConfigureAwait(false);
		}
		catch (TimeoutException exception)
		{
			await link.BreakAsync().ConfigureAwait(false);

			throw new IOException("The process of the account does not answer.", exception);
		}
		finally
		{
			_ = _files.TryRemove(id, out _);
		}
	}

	private void TakeFiles(uint id, byte[] fields)
	{
		if (id == 0 || id > Volatile.Read(ref _asked) || fields.Length > SshAccountServiceLimits.MAXIMUM_REPLY)
		{
			throw SshUserLink.Malformed();
		}

		// One that nobody waits for any more is dropped.
		if (_files.TryGetValue(id, out TaskCompletionSource<ReadOnlyMemory<byte>>? waiting))
		{
			_ = waiting.TrySetResult(fields);
		}
	}

	private void FailFiles()
	{
		foreach (TaskCompletionSource<ReadOnlyMemory<byte>> waiting in _files.Values)
		{
			_ = waiting.TrySetException(Gone());
		}
	}
}
