// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Collections.Concurrent;

using GoldBull.Ssh.Server.Separation.Protocol;

namespace GoldBull.Ssh.Server.Separation.Remote;

/// <summary>The network process's end of the channel to the monitor, shared by all that the connection does.</summary>
/// <remarks>
/// <para>
/// One message is written at a time, and whoever else has one waits, so nothing queues up in front of the channel. A
/// reply goes to the exchange of its correlation number. A message with the number zero is one the monitor sends of its
/// own accord, and it goes to the handler given here.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
/// <param name="channel">The channel to the monitor, which the link does not own.</param>
/// <param name="unsolicited">
/// What takes the messages nothing asked for, and owns them. It is called where the channel is read, so it does not wait
/// for anything that needs another message.
/// </param>
/// <param name="replied">
/// What sees each reply before whoever asked does, also where the channel is read, so that what a reply names is known
/// before anything for it arrives.
/// </param>
internal sealed class SshMonitorLink(
	Stream channel,
	Func<SshMonitorMessage, CancellationToken, ValueTask> unsolicited,
	Action<SshMonitorMessage>? replied = null) : IDisposable
{
	private readonly SemaphoreSlim _writing = new(1, 1);
	private readonly ConcurrentDictionary<uint, SshMonitorExchange> _exchanges = new();
	private uint _correlation;
	private volatile bool _ended;

	/// <summary>Reads the channel until the monitor closes it.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that completes when the monitor closed the channel.</returns>
	/// <exception cref="SshException">Thrown when what arrives is not a message of the monitor.</exception>
	/// <exception cref="IOException">Thrown when the channel fails.</exception>
	public async Task RunAsync(CancellationToken cancellationToken = default)
	{
		try
		{
			while (await SshMonitorCodec.ReadAsync(channel, SshMonitorSender.Monitor, cancellationToken).ConfigureAwait(false) is { } message)
			{
				if (message.Correlation == 0)
				{
					await unsolicited(message, cancellationToken).ConfigureAwait(false);
				}
				else if (_exchanges.TryGetValue(message.Correlation, out SshMonitorExchange? exchange))
				{
					replied?.Invoke(message);
					await exchange.DeliverAsync(message, cancellationToken).ConfigureAwait(false);
				}
				else
				{
					// A reply to a request that was given up.
					message.Erase();
				}
			}
		}
		finally
		{
			End();
		}
	}

	/// <summary>Sends a request that is answered.</summary>
	/// <param name="request">The request, whose correlation number is set here; the caller still owns it.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the exchange the replies come to.</returns>
	/// <exception cref="IOException">Thrown when the channel ended or fails.</exception>
	public async ValueTask<SshMonitorExchange> OpenAsync(SshMonitorMessage request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		uint correlation = Interlocked.Increment(ref _correlation);

		// Zero marks what answers nothing.
		if (correlation == 0)
		{
			correlation = Interlocked.Increment(ref _correlation);
		}

		SshMonitorExchange exchange = new(correlation, number => _ = _exchanges.TryRemove(number, out _));
		_exchanges[correlation] = exchange;
		bool sent = false;

		try
		{
			// Looked at after the exchange is listed, so that the end of the channel cannot miss it.
			if (_ended)
			{
				throw Ended();
			}

			request.Correlation = correlation;
			await WriteAsync(request, cancellationToken).ConfigureAwait(false);
			sent = true;

			return exchange;
		}
		finally
		{
			if (!sent)
			{
				exchange.Dispose();
			}
		}
	}

	/// <summary>Sends a message that is not answered.</summary>
	/// <param name="message">The message; the caller still owns it.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes once the message is written.</returns>
	/// <exception cref="IOException">Thrown when the channel ended or fails.</exception>
	public ValueTask PostAsync(SshMonitorMessage message, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(message);

		if (_ended)
		{
			throw Ended();
		}

		message.Correlation = 0;

		return WriteAsync(message, cancellationToken);
	}

	/// <summary>Takes no further request and fails what waits for a reply, as the monitor gave the connection up.</summary>
	public void Abort() => End();

	/// <summary>Fails what waits for a reply. The reading ends when the channel is closed.</summary>
	public void Dispose()
	{
		End();
		_writing.Dispose();
	}

	private static IOException Ended() => new("The channel to the monitor ended.");

	private void End()
	{
		_ended = true;

		foreach (SshMonitorExchange exchange in _exchanges.Values)
		{
			exchange.Complete();
		}
	}

	private async ValueTask WriteAsync(SshMonitorMessage message, CancellationToken cancellationToken)
	{
		ArrayBufferWriter<byte> frame = new();

		try
		{
			SshMonitorCodec.Write(message, frame);
			await _writing.WaitAsync(cancellationToken).ConfigureAwait(false);

			try
			{
				// Not cancelled once it began: half a message would spoil every one after it.
				await channel.WriteAsync(frame.WrittenMemory, CancellationToken.None).ConfigureAwait(false);
				await channel.FlushAsync(CancellationToken.None).ConfigureAwait(false);
			}
			finally
			{
				_ = _writing.Release();
			}
		}
		finally
		{
			// A frame may hold a password or a secret.
			frame.Clear();
		}
	}
}
