// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Threading.Channels;

namespace GoldBull.Ssh.Client.Doubles;

/// <summary>
/// A server that reads global requests from the wire itself, so that a test sees every one and can leave them
/// unanswered (RFC 4254 section 4).
/// </summary>
internal sealed class WireServer : IAsyncDisposable
{
	private const byte GLOBAL_REQUEST = 80;
	private const byte REQUEST_FAILURE = 82;

	private readonly Channel<(string Name, bool WantReply)> _requests = System.Threading.Channels.Channel.CreateUnbounded<(string, bool)>();
	private volatile bool _silent;

	public TestServer Server { get; } = new();

	/// <summary>Gets or sets a value indicating whether requests are left unanswered.</summary>
	public bool Silent
	{
		get => _silent;
		set => _silent = value;
	}

	public ValueTask<(string Name, bool WantReply)> NextRequestAsync(CancellationToken cancellationToken) => _requests.Reader.ReadAsync(cancellationToken);

	/// <summary>Serves the next connect until it ends.</summary>
	public async Task ServeAsync(CancellationToken cancellationToken)
	{
		InMemoryCarrier carrier = await Server.Connector.AcceptAsync(cancellationToken);
		SshTransport transport = await Server.AcceptTransportAsync(carrier, cancellationToken);
		await transport.AcceptServiceAsync(cancellationToken);

		while (true)
		{
			SshMessage message = await transport.ReceiveAsync(cancellationToken);

			if (message.Number == AuthenticationWire.REQUEST)
			{
				foreach (SshMessage reply in TestServer.AnswerPassword(SshAuthenticationMessages.ParseRequest(message)))
				{
					await transport.SendAsync(reply, cancellationToken);
				}
			}
			else if (message.Number == GLOBAL_REQUEST)
			{
				PeerDataReader reader = new(message.Body);
				(string Name, bool WantReply) request = (reader.ReadText(), reader.ReadBoolean());
				await _requests.Writer.WriteAsync(request, cancellationToken);

				if (request.WantReply && !Silent)
				{
					await transport.SendAsync(new SshMessage(REQUEST_FAILURE, ReadOnlyMemory<byte>.Empty), cancellationToken);
				}
			}
		}
	}

	public ValueTask DisposeAsync() => Server.DisposeAsync();
}
