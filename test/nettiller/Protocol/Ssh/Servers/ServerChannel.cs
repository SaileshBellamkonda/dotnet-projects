// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using LibraryChannel = GoldBull.Ssh.Channels.ISshChannel;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// What the programs of the in-process server do with their channel. A client that is gone is no failure of the server, so a write or a close that cannot be made any more says so and no more.
/// </summary>
internal static class ServerChannel
{
	// A channel that the handler of a request ends is closed a moment after it returned, so that the answer to the request is sent first.
	private static readonly TimeSpan _replyMargin = TimeSpan.FromMilliseconds(50);

	/// <summary>Writes to the client, waiting for its window.</summary>
	/// <param name="channel">The channel.</param>
	/// <param name="data">The bytes.</param>
	/// <param name="cancellationToken">A token that abandons the write.</param>
	/// <returns><see langword="false"/> when the client is gone or the channel is closed.</returns>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A client that is gone is not told anything, however the write fails.")]
	internal static async Task<bool> TryWriteAsync(LibraryChannel channel, ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default)
	{
		try
		{
			await channel.Stream.WriteAsync(data, cancellationToken).ConfigureAwait(false);
			return true;
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			_ = ex;
			return false;
		}
	}

	/// <summary>Writes text to the client as UTF-8.</summary>
	/// <param name="channel">The channel.</param>
	/// <param name="text">The text.</param>
	/// <param name="cancellationToken">A token that abandons the write.</param>
	/// <returns><see langword="false"/> when the client is gone or the channel is closed.</returns>
	internal static Task<bool> TryWriteAsync(LibraryChannel channel, string text, CancellationToken cancellationToken = default) =>
		TryWriteAsync(channel, Encoding.UTF8.GetBytes(text), cancellationToken);

	/// <summary>Ends a program: the end of the output, the exit status and the close.</summary>
	/// <param name="channel">The channel.</param>
	/// <param name="exitStatus">The exit status.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that completes when the close was sent or cannot be.</returns>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Closing a channel that the client (or the server) already closed carries no information.")]
	internal static async Task TryCloseAsync(LibraryChannel channel, uint exitStatus, CancellationToken cancellationToken = default)
	{
		try
		{
			await channel.CompleteWritesAsync(cancellationToken).ConfigureAwait(false);
			_ = await channel.SendRequestAsync(SshSessionRequests.Exit(new SshSessionExit { ExitStatus = exitStatus }), cancellationToken).ConfigureAwait(false);
			await channel.DisposeAsync().ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			_ = ex;
		}
	}

	/// <summary>Ends a program from the handler of the request that started it, after the answer to the request.</summary>
	/// <param name="channel">The channel.</param>
	/// <param name="exitStatus">The exit status.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that completes when the close was sent or cannot be.</returns>
	internal static async Task CloseAfterTheReplyAsync(LibraryChannel channel, uint exitStatus, CancellationToken cancellationToken = default)
	{
		await Task.Delay(_replyMargin, cancellationToken).ConfigureAwait(false);
		await TryCloseAsync(channel, exitStatus, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Consumes what the client sends and throws it away, so that its window never fills.</summary>
	/// <param name="channel">The channel.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that completes at the end of the input or of the connection.</returns>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The end of the channel or of the connection ends the reading, however it shows.")]
	internal static async Task DrainAsync(LibraryChannel channel, CancellationToken cancellationToken = default)
	{
		byte[] buffer = new byte[16 * 1024];
		try
		{
			while (await channel.Stream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false) > 0)
			{
			}
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			_ = ex;
		}
	}
}
