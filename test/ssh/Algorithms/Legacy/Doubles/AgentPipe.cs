// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;

namespace GoldBull.Ssh.Algorithms.Legacy.Doubles;

/// <summary>An agent of the library with one client that writes the messages itself (RFC 9987 section 5).</summary>
internal sealed class AgentPipe : IAsyncDisposable
{
	public const byte SUCCESS = 6;
	public const byte SIGN_REQUEST = 13;
	public const byte SIGN_RESPONSE = 14;
	public const byte ADD_IDENTITY = 17;

	private readonly SshAgent _agent;
	private readonly InMemoryCarrier _client;
	private readonly CancellationTokenSource _stop = new();
	private readonly Task _serving;

	public AgentPipe(ISshRegistry registry)
	{
		_agent = new SshAgent(registry);
		(_client, InMemoryCarrier server) = InMemoryCarrier.CreatePair();
		_serving = _agent.ServeAsync(server, _stop.Token);
	}

	public async Task<(byte Type, byte[] Contents)> RequestAsync(byte type, PeerDataWriter contents, CancellationToken cancellationToken)
	{
		byte[] body = contents.ToArray();
		byte[] frame = new PeerDataWriter().WriteUInt32((uint)body.Length + 1).WriteByte(type).WriteRaw(body).ToArray();
		await _client.Stream.WriteAsync(frame, cancellationToken).ConfigureAwait(false);
		byte[] length = new byte[sizeof(uint)];
		await _client.Stream.ReadExactlyAsync(length, cancellationToken).ConfigureAwait(false);
		byte[] reply = new byte[BinaryPrimitives.ReadUInt32BigEndian(length)];
		await _client.Stream.ReadExactlyAsync(reply, cancellationToken).ConfigureAwait(false);

		return (reply[0], reply[1..]);
	}

	public async ValueTask DisposeAsync()
	{
		await _agent.DisposeAsync().ConfigureAwait(false);
		await _stop.CancelAsync().ConfigureAwait(false);
		await _serving.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
		await _client.DisposeAsync().ConfigureAwait(false);
		_stop.Dispose();
	}
}
