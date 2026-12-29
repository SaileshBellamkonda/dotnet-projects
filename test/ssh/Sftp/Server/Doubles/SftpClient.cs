// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Collections.Concurrent;

using Microsoft.Extensions.DependencyInjection;

using static GoldBull.Ssh.Sftp.Server.Tests.Doubles.Sftp;

namespace GoldBull.Ssh.Sftp.Server.Tests.Doubles;

/// <summary>
/// A client that writes SFTP packets as a test states them, over the SSH connection of its own.
/// </summary>
internal sealed class SftpClient : IAsyncDisposable
{
	private readonly ServiceProvider _provider;
	private SshTransport? _transport;
	private SshConnection? _connection;
	private ISshChannel? _channel;
	private readonly ExitStatuses _exits = new();
	private uint _id;

	private SftpClient(ServiceProvider provider) => _provider = provider;

	/// <summary>Gets or sets the version whose layouts are written; <c>INIT</c> sets it.</summary>
	public uint Version { get; set; } = 3;

	public SshConnection Connection => _connection ?? throw new InvalidOperationException("There is no connection.");

	public ISshChannel Channel => _channel ?? throw new InvalidOperationException("There is no channel.");

	/// <summary>Gets the statuses the server reported with <c>exit-status</c>, in order.</summary>
	public IReadOnlyCollection<uint?> ExitReports => _exits.Seen;

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The caller owns the client.")]
	public static async Task<SftpClient> LogInAsync(ISshCarrier carrier, string user, CancellationToken cancellationToken)
	{
		ServiceCollection services = new();
		services.AddSsh();
		SftpClient client = new(services.BuildServiceProvider());

		SshClientTransportOptions options = new()
		{
			Registry = client._provider.GetRequiredService<ISshRegistry>(),
			HostName = "server.example",
			HostKeyVerifier = new TrustingVerifier(),
		};
		client._transport = await SshTransport.ConnectAsync(carrier, options, cancellationToken);
		await client._transport.RequestServiceAsync("ssh-userauth", cancellationToken);

		SshAuthenticationRequest request = new()
		{
			UserName = user,
			ServiceName = "ssh-connection",
			MethodName = "password",
			MethodFields = new PeerDataWriter().WriteBoolean(false).WriteString(SftpHost.PASSWORD).ToArray(),
		};
		await client._transport.SendAsync(SshAuthenticationMessages.Request(request), cancellationToken);
		SshMessage answer = await client._transport.ReceiveAsync(cancellationToken);

		while (answer.Number == SshMessageNumbers.USERAUTH_BANNER)
		{
			answer = await client._transport.ReceiveAsync(cancellationToken);
		}

		Assert.Equal(SshMessageNumbers.USERAUTH_SUCCESS, answer.Number);
		client._connection = SshConnection.Start(client._transport, new SshConnectionOptions { UserName = user, ChannelRequestHandlers = [client._exits] });

		return client;
	}

	/// <summary>Opens a session channel and asks for the subsystem.</summary>
	public async Task<bool> RequestSubsystemAsync(CancellationToken cancellationToken)
	{
		_channel = await Connection.OpenChannelAsync("session", cancellationToken: cancellationToken);

		return await _channel.SendRequestAsync(SshSessionRequests.Subsystem("sftp"), cancellationToken);
	}

	/// <summary>Sends <c>INIT</c> and returns the <c>VERSION</c> that answers it.</summary>
	public async Task<SftpReply> InitializeAsync(uint version, CancellationToken cancellationToken)
	{
		await SendPacketAsync(new PeerDataWriter().WriteByte(1).WriteUInt32(version).ToArray(), cancellationToken);
		SftpReply reply = await ReceiveAsync(cancellationToken);

		Assert.Equal(VERSION, reply.Type);
		Version = reply.Id;

		return reply;
	}

	public Task SendPacketAsync(byte[] packet, CancellationToken cancellationToken)
	{
		byte[] framed = new byte[packet.Length + 4];
		BinaryPrimitives.WriteUInt32BigEndian(framed, (uint)packet.Length);
		packet.CopyTo(framed.AsSpan(4));

		return SendRawAsync(framed, cancellationToken);
	}

	/// <summary>Writes bytes to the channel as they are.</summary>
	public async Task SendRawAsync(byte[] data, CancellationToken cancellationToken)
	{
		await Channel.Stream.WriteAsync(data, cancellationToken);
		await Channel.Stream.FlushAsync(cancellationToken);
	}

	/// <summary>Sends a request and returns its identifier.</summary>
	public async Task<uint> SendAsync(byte type, CancellationToken cancellationToken, Action<PeerDataWriter>? fields = null)
	{
		PeerDataWriter packet = new PeerDataWriter().WriteByte(type).WriteUInt32(++_id);
		fields?.Invoke(packet);
		await SendPacketAsync(packet.ToArray(), cancellationToken);

		return _id;
	}

	public async Task<SftpReply> ReceiveAsync(CancellationToken cancellationToken)
	{
		byte[] length = new byte[4];
		await Channel.Stream.ReadExactlyAsync(length, cancellationToken);
		byte[] packet = new byte[BinaryPrimitives.ReadUInt32BigEndian(length)];
		await Channel.Stream.ReadExactlyAsync(packet, cancellationToken);

		return new SftpReply(packet[0], BinaryPrimitives.ReadUInt32BigEndian(packet.AsSpan(1)), packet[5..]);
	}

	/// <summary>Reads what is left until the server closes.</summary>
	/// <returns>The number of bytes that still arrived.</returns>
	public async Task<long> ReadToCloseAsync(CancellationToken cancellationToken)
	{
		using MemoryStream rest = new();
		await Channel.Stream.CopyToAsync(rest, cancellationToken);

		return rest.Length;
	}

	/// <summary>Sends a request and returns its reply.</summary>
	public async Task<SftpReply> RequestAsync(byte type, CancellationToken cancellationToken, Action<PeerDataWriter>? fields = null)
	{
		uint id = await SendAsync(type, cancellationToken, fields);
		SftpReply reply = await ReceiveAsync(cancellationToken);
		Assert.Equal(id, reply.Id);

		return reply;
	}

	/// <summary>Sends a request that names one path or handle.</summary>
	public Task<SftpReply> PathAsync(byte type, string path, CancellationToken cancellationToken) =>
		RequestAsync(type, cancellationToken, fields => fields.WriteString(path));

	public Task<SftpReply> HandleAsync(byte type, byte[] handle, CancellationToken cancellationToken) =>
		RequestAsync(type, cancellationToken, fields => fields.WriteString(handle));

	/// <summary>Opens with the flags of version 3 or 4.</summary>
	public Task<SftpReply> OpenFileAsync(string path, uint flags, CancellationToken cancellationToken) =>
		RequestAsync(OPEN, cancellationToken, fields => WriteEmptyAttributes(fields.WriteString(path).WriteUInt32(flags)));

	/// <summary>Opens with the desired access and flags of version 5 or 6.</summary>
	public Task<SftpReply> OpenFileAsync(string path, uint access, uint flags, CancellationToken cancellationToken) =>
		RequestAsync(OPEN, cancellationToken, fields => WriteEmptyAttributes(fields.WriteString(path).WriteUInt32(access).WriteUInt32(flags)));

	/// <summary>Creates or replaces a file and returns its handle.</summary>
	public async Task<byte[]> CreateAsync(string path, CancellationToken cancellationToken) => Version >= 5
		? (await OpenFileAsync(path, ACE_READ_DATA | ACE_WRITE_DATA, CREATE_TRUNCATE, cancellationToken)).Handle
		: (await OpenFileAsync(path, FXF_READ | FXF_WRITE | FXF_CREAT | FXF_TRUNC, cancellationToken)).Handle;

	public Task<SftpReply> ReadAsync(byte[] handle, ulong offset, uint length, CancellationToken cancellationToken) =>
		RequestAsync(READ, cancellationToken, fields => fields.WriteString(handle).WriteUInt64(offset).WriteUInt32(length));

	public async Task<uint> WriteAsync(byte[] handle, ulong offset, byte[] data, CancellationToken cancellationToken) =>
		(await RequestAsync(WRITE, cancellationToken, fields => fields.WriteString(handle).WriteUInt64(offset).WriteString(data))).Status;

	/// <summary>Creates a file with a content and returns the status of the first request that failed.</summary>
	public async Task<uint> UploadAsync(string path, byte[] content, CancellationToken cancellationToken)
	{
		byte[] handle = await CreateAsync(path, cancellationToken);
		uint status = OK;

		for (int offset = 0; offset < content.Length && status == OK; offset += 32768)
		{
			status = await WriteAsync(handle, (ulong)offset, content[offset..Math.Min(content.Length, offset + 32768)], cancellationToken);
		}

		_ = await HandleAsync(CLOSE, handle, cancellationToken);

		return status;
	}

	/// <summary>Sets the size or the permissions of a path.</summary>
	public async Task<uint> SetAttributesAsync(string path, CancellationToken cancellationToken, ulong? size = null, uint? permissions = null) =>
		(await RequestAsync(SETSTAT, cancellationToken, fields =>
		{
			fields.WriteString(path).WriteUInt32((size is null ? 0U : 0x1U) | (permissions is null ? 0U : 0x4U));

			if (Version >= 4)
			{
				fields.WriteByte(1);
			}

			if (size is not null)
			{
				fields.WriteUInt64(size.Value);
			}

			if (permissions is not null)
			{
				fields.WriteUInt32(permissions.Value);
			}
		})).Status;

	/// <summary>Gets the attributes with <c>STAT</c> or <c>LSTAT</c>.</summary>
	public async Task<ReplyAttributes> StatAsync(string path, CancellationToken cancellationToken, byte type = STAT)
	{
		SftpReply reply = await RequestAsync(type, cancellationToken, fields =>
		{
			fields.WriteString(path);

			if (Version >= 4)
			{
				fields.WriteUInt32(0x5);
			}
		});
		Assert.Equal(ATTRS, reply.Type);

		return ReplyAttributes.Read(reply.Read(), Version);
	}

	public Task<SftpReply> ExtendedAsync(string name, CancellationToken cancellationToken, Action<PeerDataWriter>? fields = null) =>
		RequestAsync(EXTENDED, cancellationToken, packet =>
		{
			packet.WriteString(name);
			fields?.Invoke(packet);
		});

	public async ValueTask DisposeAsync()
	{
		if (_connection is not null)
		{
			await _connection.DisposeAsync();
		}

		if (_transport is not null)
		{
			await _transport.DisposeAsync();
		}

		await _provider.DisposeAsync();
	}

	private void WriteEmptyAttributes(PeerDataWriter fields)
	{
		fields.WriteUInt32(0);

		if (Version >= 4)
		{
			fields.WriteByte(1);
		}
	}

	private sealed class ExitStatuses : ISshChannelRequestHandler
	{
		public ConcurrentQueue<uint?> Seen { get; } = new();

		public string ChannelType => "session";

		public string RequestName => SshSessionRequestNames.EXIT_STATUS;

		public ValueTask<bool> HandleAsync(ISshChannel channel, SshRequest request, CancellationToken cancellationToken = default)
		{
			Seen.Enqueue(SshSessionRequests.ParseExit(request).ExitStatus);

			return ValueTask.FromResult(true);
		}
	}

	private sealed class TrustingVerifier : ISshHostKeyVerifier
	{
		public ValueTask<SshHostKeyVerification> VerifyAsync(SshHostKeyContext context, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshHostKeyVerification { Decision = SshHostKeyDecision.Trusted });
	}
}
