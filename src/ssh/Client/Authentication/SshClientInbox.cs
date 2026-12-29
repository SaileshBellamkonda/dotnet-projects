// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Protocol.Transport;

namespace GoldBull.Ssh.Client.Authentication;

/// <summary>
/// The messages of the server while the client authenticates, banners taken out, with one message read ahead while a
/// method is busy with the last one.
/// </summary>
/// <remarks>Specification: RFC 4252 section 5.4; RFC 4256 section 3.2.</remarks>
internal sealed class SshClientInbox(SshTransport transport, SshClientBanners banners)
{
	private Task<SshMessage>? _next;
	private int _sent;

	/// <summary>Notes that the client is about to send, so that what arrives from now on answers it.</summary>
	public void Sending() => Interlocked.Increment(ref _sent);

	public async ValueTask<SshMessage> ReceiveAsync(CancellationToken cancellationToken)
	{
		Task<SshMessage> next = _next ?? ReadAsync(cancellationToken);
		SshMessage message = await next.WaitAsync(cancellationToken).ConfigureAwait(false);
		_next = null;

		return message;
	}

	/// <summary>
	/// Reads the next message now and reports it, or the failure to read it, when it comes before the client has sent
	/// anything.
	/// </summary>
	public void ReadAhead(Action<Task<SshMessage>> tooEarly, CancellationToken cancellationToken)
	{
		if (_next is not null)
		{
			return;
		}

		int sent = Volatile.Read(ref _sent);
		_next = ReadAsync(cancellationToken);
		_ = _next.ContinueWith(
			read =>
			{
				// The failure is looked at here also, so that a read nobody waits for any more does not go unobserved.
				_ = read.Exception;

				if (Volatile.Read(ref _sent) == sent)
				{
					tooEarly(read);
				}
			},
			CancellationToken.None,
			TaskContinuationOptions.ExecuteSynchronously,
			TaskScheduler.Default);
	}

	private async Task<SshMessage> ReadAsync(CancellationToken cancellationToken)
	{
		while (true)
		{
			SshMessage message = await transport.ReceiveAsync(cancellationToken).ConfigureAwait(false);

			if (message.Number != SshMessageNumbers.USERAUTH_BANNER)
			{
				return message;
			}

			await banners.TakeAsync(message, cancellationToken).ConfigureAwait(false);
		}
	}
}
