// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Runtime.ExceptionServices;

namespace GoldBull.Ssh.Sftp.Client;

/// <summary>The files a folder transfer moves at once.</summary>
/// <remarks>
/// <para>
/// The first failure stops the others and is the one the transfer throws. When the transfer ends, no file of it is moving
/// any more.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
internal sealed class SshSftpFileBatch : IDisposable
{
	private readonly CancellationTokenSource _stop;
	private readonly List<Task> _moving = [];
	private readonly int _most;
	private ExceptionDispatchInfo? _failure;

	private SshSftpFileBatch(int most, CancellationToken cancellationToken)
	{
		_most = most;
		_stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
	}

	/// <summary>Gets the token that ends everything the transfer does.</summary>
	public CancellationToken Token => _stop.Token;

	/// <summary>Runs a folder transfer and waits for its files.</summary>
	/// <param name="most">The files that move at once.</param>
	/// <param name="walk">Goes through the folder and hands each file over.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that completes when every file has moved.</returns>
	public static async Task RunAsync(int most, Func<SshSftpFileBatch, Task> walk, CancellationToken cancellationToken)
	{
		using SshSftpFileBatch batch = new(most, cancellationToken);

		try
		{
			await walk(batch).ConfigureAwait(false);
			await Task.WhenAll(batch._moving).ConfigureAwait(false);
		}
		catch
		{
			await batch._stop.CancelAsync().ConfigureAwait(false);
			await Task.WhenAll(batch._moving).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
			batch._failure?.Throw();

			throw;
		}
	}

	/// <summary>Starts to move a file once fewer than the most are moving.</summary>
	public async ValueTask AddAsync(Func<CancellationToken, Task> move)
	{
		while (_moving.Count >= _most)
		{
			Task done = await Task.WhenAny(_moving).ConfigureAwait(false);
			_ = _moving.Remove(done);
			await done.ConfigureAwait(false);
		}

		_stop.Token.ThrowIfCancellationRequested();
		_moving.Add(MoveAsync(move));
	}

	public void Dispose() => _stop.Dispose();

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The failure is kept and thrown to the caller of the transfer.")]
	private async Task MoveAsync(Func<CancellationToken, Task> move)
	{
		try
		{
			await move(_stop.Token).ConfigureAwait(false);
		}
		catch (Exception failure)
		{
			// What fails because the transfer is being stopped is not why it stopped.
			if (!_stop.IsCancellationRequested)
			{
				_ = Interlocked.CompareExchange(ref _failure, ExceptionDispatchInfo.Capture(failure), null);
				await _stop.CancelAsync().ConfigureAwait(false);
			}

			throw;
		}
	}
}
