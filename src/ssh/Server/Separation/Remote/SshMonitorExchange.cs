// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Threading.Channels;

using GoldBull.Ssh.Server.Separation.Protocol;

namespace GoldBull.Ssh.Server.Separation.Remote;

/// <summary>One request to the monitor and the replies that carry its correlation number.</summary>
/// <remarks>
/// <para>
/// A request is answered by one reply or by several, so the one that sent it says when the last has come, by disposing of
/// the exchange. Replies that wait to be read are bounded; while they are full the channel is not read further.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
internal sealed class SshMonitorExchange : IDisposable
{
	// The replies that wait to be read.
	private const int WAITING = 64;

	private readonly Channel<SshMonitorMessage> _replies = Channel.CreateBounded<SshMonitorMessage>(WAITING);
	private readonly Action<uint> _forget;

	/// <summary>Initializes a new instance of the <see cref="SshMonitorExchange"/> class.</summary>
	/// <param name="correlation">The number of the request.</param>
	/// <param name="forget">What takes the exchange out of the link.</param>
	public SshMonitorExchange(uint correlation, Action<uint> forget)
	{
		Correlation = correlation;
		_forget = forget;
	}

	/// <summary>Gets the number the request and its replies carry.</summary>
	public uint Correlation { get; }

	/// <summary>Reads the next reply.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the reply, which the caller then owns and erases.</returns>
	/// <exception cref="IOException">Thrown when the channel to the monitor ended.</exception>
	public async ValueTask<SshMonitorMessage> ReadAsync(CancellationToken cancellationToken = default)
	{
		try
		{
			return await _replies.Reader.ReadAsync(cancellationToken).ConfigureAwait(false);
		}
		catch (ChannelClosedException exception)
		{
			throw new IOException("The channel to the monitor ended.", exception);
		}
	}

	/// <summary>Takes a reply that arrived, waiting while the exchange holds as many as it may.</summary>
	/// <param name="reply">The reply, which is erased when nobody is to read it.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes once the reply is held or dropped.</returns>
	public async ValueTask DeliverAsync(SshMonitorMessage reply, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(reply);

		try
		{
			await _replies.Writer.WriteAsync(reply, cancellationToken).ConfigureAwait(false);
		}
		catch (ChannelClosedException)
		{
			reply.Erase();
		}
	}

	/// <summary>Takes no further reply; those already held can still be read.</summary>
	public void Complete() => _ = _replies.Writer.TryComplete();

	/// <summary>Ends the exchange and erases the replies nobody read.</summary>
	public void Dispose()
	{
		_forget(Correlation);
		Complete();

		while (_replies.Reader.TryRead(out SshMonitorMessage? reply))
		{
			reply.Erase();
		}
	}
}
