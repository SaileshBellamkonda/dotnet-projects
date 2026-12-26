// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Utils.Processes;

/// <summary>Reads one output pipe to its end and keeps no more than a limit of it.</summary>
internal abstract class ProcessOutput
{
	/// <summary>The number of bytes read at a time.</summary>
	protected const int BUFFER_SIZE = 16_384;

	/// <summary>Gets or sets a value indicating whether something of the output is missing.</summary>
	/// <value><see langword="true"/> once the limit was passed or the pipe was given up.</value>
	public bool Truncated { get; protected set; }

	/// <summary>Gets the output as text.</summary>
	/// <value>The text, or an empty string when the output is not kept as text.</value>
	public virtual string Text => string.Empty;

	/// <summary>Reads the pipe until it ends or is given up. The rest past the limit is read and dropped.</summary>
	/// <param name="source">The pipe, which is disposed.</param>
	/// <param name="stopProgram">Called when the output cannot be stored, so that the program is not left blocked.</param>
	/// <param name="abandon">Canceled to give the pipe up.</param>
	/// <returns>A <see cref="Task"/> that completes when nothing more will be stored.</returns>
	public async Task ReadToEndAsync(Stream source, Action stopProgram, CancellationToken abandon)
	{
		byte[] buffer = new byte[BUFFER_SIZE];
		await using (source.ConfigureAwait(false))
		{
			try
			{
				int count;
				while ((count = await ReadAsync(source, buffer, abandon).ConfigureAwait(false)) > 0)
				{
					await StoreAsync(buffer.AsMemory(0, count), abandon).ConfigureAwait(false);
				}
			}
			catch (OperationCanceledException) when (abandon.IsCancellationRequested)
			{
				Truncated = true;
			}
			catch
			{
				stopProgram();
				throw;
			}
		}

		Complete();
	}

	/// <summary>Stores a part of the output.</summary>
	/// <param name="bytes">The part.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the part is stored.</returns>
	protected abstract ValueTask StoreAsync(ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken);

	/// <summary>Stores what is left once no more bytes come.</summary>
	protected virtual void Complete()
	{
	}

	private static async Task<int> ReadAsync(Stream source, byte[] buffer, CancellationToken abandon)
	{
		// A read from a pipe on Windows does not observe the token, so the wait has to.
		Task<int> read = source.ReadAsync(buffer, abandon).AsTask();
		try
		{
			return await read.WaitAsync(abandon).ConfigureAwait(false);
		}
		catch (IOException)
		{
			return 0;
		}
		catch (OperationCanceledException)
		{
			_ = read.ContinueWith(
				static task => _ = task.Exception,
				CancellationToken.None,
				TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
				TaskScheduler.Default);
			throw;
		}
	}
}
