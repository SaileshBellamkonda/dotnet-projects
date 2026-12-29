// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.Net;
using System.Threading.Channels;

namespace GoldBull.Ssh.Authentication.Gssapi.Doubles;

/// <summary>The message numbers of GSS-API authentication (RFC 4462 sections 3.3 to 3.9).</summary>
internal static class GssNumbers
{
	public const byte REQUEST = 50;
	public const byte RESPONSE = 60;
	public const byte TOKEN = 61;
	public const byte EXCHANGE_COMPLETE = 63;
	public const byte ERROR = 64;
	public const byte ERRTOK = 65;
	public const byte MIC = 66;
}

/// <summary>What both context doubles share: the fixed session and the check of the declared messages.</summary>
internal abstract class MethodContext(IReadOnlyList<SshMessageDeclaration> declared, bool server) : ISshAuthenticationContext
{
	private readonly Channel<SshMessage> _sent = Channel.CreateUnbounded<SshMessage>();

	/// <summary>Gets the session identifier of every test connection.</summary>
	public static byte[] Session { get; } = [.. Enumerable.Range(0, 32).Select(static value => (byte)value)];

	public string UserName { get; init; } = "alice";

	public string ServiceName => "ssh-connection";

	public ReadOnlyMemory<byte> SessionId => Session;

	public SshTransportProtections Protection => SshTransportProtections.Confidentiality | SshTransportProtections.Integrity;

	public IDisposable? KeyExchangeState { get; init; }

	/// <summary>Gets every message the method sent, in order.</summary>
	public ConcurrentQueue<SshMessage> Sent { get; } = new();

	/// <summary>Gets the messages that are still to be passed on.</summary>
	public ChannelReader<SshMessage> Pending => _sent.Reader;

	/// <summary>Returns the bytes an integrity code of a method covers (RFC 4462 sections 3.5 and 4).</summary>
	public static byte[] CoveredBytes(string method, string user = "alice", byte[]? session = null) => new PeerDataWriter()
		.WriteString(session ?? Session)
		.WriteByte(GssNumbers.REQUEST)
		.WriteString(user)
		.WriteString("ssh-connection")
		.WriteString(method)
		.ToArray();

	public ValueTask SendAsync(SshMessage message, CancellationToken cancellationToken = default)
	{
		CheckDeclared(message.Number, server);

		return RecordAsync(new SshMessage(message.Number, message.Body.ToArray()), cancellationToken);
	}

	/// <summary>Ends <see cref="Pending"/> once the run has ended.</summary>
	public void Complete() => _sent.Writer.TryComplete();

	/// <summary>Waits for the method's next message and fails when the method ends without one.</summary>
	public async Task<SshMessage> NextAsync(Task run, CancellationToken cancellationToken)
	{
		Task<bool> available = _sent.Reader.WaitToReadAsync(cancellationToken).AsTask();

		if (await Task.WhenAny(available, run) == run && !_sent.Reader.TryPeek(out _))
		{
			await run;
			Assert.Fail("The method ended without sending a message.");
		}

		await available;

		return await _sent.Reader.ReadAsync(cancellationToken);
	}

	protected ValueTask RecordAsync(SshMessage message, CancellationToken cancellationToken)
	{
		Sent.Enqueue(message);

		return _sent.Writer.WriteAsync(message, cancellationToken);
	}

	protected void CheckDeclared(byte number, bool sentByServer) =>
		Assert.Contains(declared, message => message.Number == number && message.SentByServer == sentByServer);
}

/// <summary>One run of a client's method. A request is recorded as message 50 with the method fields.</summary>
internal sealed class ClientContext(IReadOnlyList<SshMessageDeclaration> declared) : MethodContext(declared, server: false), ISshClientAuthenticationContext
{
	private readonly Channel<SshAuthenticationReply> _replies = Channel.CreateUnbounded<SshAuthenticationReply>();

	public string HostName { get; init; } = "server.example.com";

	public int Port => 22;

	public IReadOnlyDictionary<string, ReadOnlyMemory<byte>> PeerExtensions => ReadOnlyDictionary<string, ReadOnlyMemory<byte>>.Empty;

	public SshClientAuthenticationOptions Options { get; } = new();

	/// <summary>Gets a value indicating whether the method gave its request up.</summary>
	public bool Abandoned { get; private set; }

	public void AbandonRequest() => Abandoned = true;

	public ValueTask SendRequestAsync(ReadOnlyMemory<byte> methodFields, CancellationToken cancellationToken = default) =>
		RecordAsync(new SshMessage(GssNumbers.REQUEST, methodFields.ToArray()), cancellationToken);

	public ValueTask<SshAuthenticationReply> ReceiveAsync(CancellationToken cancellationToken = default) =>
		_replies.Reader.ReadAsync(cancellationToken);

	/// <summary>Sends a message of the method to the client.</summary>
	public void Reply(byte number, PeerDataWriter? body = null)
	{
		CheckDeclared(number, sentByServer: true);
		Assert.True(_replies.Writer.TryWrite(new SshAuthenticationReply
		{
			Status = SshAuthenticationStatus.MethodMessage,
			Message = new SshMessage(number, body?.ToArray() ?? []),
		}));
	}

	/// <summary>Answers the request with success or failure.</summary>
	public void Finish(SshAuthenticationStatus status) =>
		Assert.True(_replies.Writer.TryWrite(new SshAuthenticationReply { Status = status, RemainingMethods = ["password"] }));
}

/// <summary>One run of a server's method.</summary>
internal sealed class ServerContext(IReadOnlyList<SshMessageDeclaration> declared) : MethodContext(declared, server: true), ISshServerAuthenticationContext
{
	private readonly Channel<SshMessage> _received = Channel.CreateUnbounded<SshMessage>();

	public ReadOnlyMemory<byte> RequestFields { get; init; }

	public EndPoint? RemoteEndPoint => null;

	public ValueTask<SshMessage> ReceiveAsync(CancellationToken cancellationToken = default) => _received.Reader.ReadAsync(cancellationToken);

	/// <summary>Sends a message of the client to the method.</summary>
	public void Push(byte number, PeerDataWriter? body = null)
	{
		CheckDeclared(number, sentByServer: false);
		Assert.True(_received.Writer.TryWrite(new SshMessage(number, body?.ToArray() ?? [])));
	}
}
