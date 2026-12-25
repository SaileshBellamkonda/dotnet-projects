// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Net;
using System.Text;

using GoldBull.Ssh.Carriers.ProxyProtocol.Doubles;

namespace GoldBull.Ssh.Carriers.ProxyProtocol;

public sealed partial class ProxyProtocolTests
{
	[Fact]
	[Trait("Case", "TC-PROXY-001")]
	public async Task HeaderSource_IsTheClientOfChecksAndLimits()
	{
		await using RelayedServer server = RelayedServer.Behind(
			Relay,
			static builder => builder.UpdateDefenceOptions(RelayedServer.OWNER, static defence => defence.MaximumUnauthenticatedPerSource = 1));
		await server.StartAsync(Token);

		await using InMemoryCarrier first = await DialAsync(server, ProxyHeader.Version1());
		Assert.StartsWith("SSH-2.0-", await ReadLineAsync(first), StringComparison.Ordinal);
		await using InMemoryCarrier second = await DialAsync(server, ProxyHeader.Version1());
		Assert.Equal(SshDisconnectReason.TooManyConnections, await ReadRefusalAsync(second));
		await using InMemoryCarrier other = await DialAsync(server, ProxyHeader.Version1($"PROXY TCP4 203.0.113.10 10.0.0.9 {ProxyHeader.SOURCE_PORT} 22"));

		Assert.StartsWith("SSH-2.0-", await ReadLineAsync(other), StringComparison.Ordinal);
		Assert.Contains(Client, server.Addresses.Asked);
		Assert.DoesNotContain(Relay, server.Addresses.Asked);
		Assert.Contains(server.Connections, static connection => Client.Equals(connection.RemoteEndPoint));
	}

	// The relay is in neither list: only the client behind it is judged.
	[Theory]
	[InlineData("203.0.113.0/24", null, null)]
	[InlineData(null, "10.0.0.1/32", null)]
	[InlineData(null, "203.0.113.9/32", SshDisconnectReason.HostNotAllowedToConnect)]
	[InlineData("10.0.0.0/8", null, SshDisconnectReason.HostNotAllowedToConnect)]
	[Trait("Case", "TC-PROXY-001")]
	public async Task AddressLists_JudgeTheHeaderSource(string? allowed, string? denied, SshDisconnectReason? refused)
	{
		await using RelayedServer server = RelayedServer.Behind(
			Relay,
			builder => builder.UpdateDefenceOptions(RelayedServer.OWNER, defence =>
			{
				if (allowed is not null)
				{
					defence.AllowedNetworks.Add(allowed);
				}

				if (denied is not null)
				{
					defence.DeniedNetworks.Add(denied);
				}
			}));
		await server.StartAsync(Token);

		await using InMemoryCarrier relayed = await DialAsync(server, ProxyHeader.Version1());

		if (refused is null)
		{
			Assert.StartsWith("SSH-2.0-", await ReadLineAsync(relayed), StringComparison.Ordinal);
		}
		else
		{
			Assert.Equal(refused, await ReadRefusalAsync(relayed));
			Assert.Contains(ProxyHeader.SOURCE, server.Log.Text, StringComparison.Ordinal);
		}
	}

	[Fact]
	[Trait("Case", "TC-PROXY-005")]
	public async Task HeaderThatIsNotExpected_IsReadByNothing()
	{
		await using RelayedServer server = RelayedServer.Create();
		await server.StartAsync(Token);

		await using InMemoryCarrier relay = await DialAsync(server, ProxyHeader.Version1());
		await DrainAsync(relay);

		Assert.Equal([Relay], server.Addresses.Asked);
	}

	// The second header is the client's own bytes, so it is a bad identification and nothing believes it.
	[Fact]
	[Trait("Case", "TC-PROXY-005")]
	public async Task HeaderSentTwice_IsReadOnce()
	{
		await using RelayedServer server = RelayedServer.Behind(Relay);
		await server.StartAsync(Token);

		await using InMemoryCarrier relay = await DialAsync(
			server,
			[.. ProxyHeader.Version1(), .. ProxyHeader.Version1("PROXY TCP4 192.0.2.1 10.0.0.9 1 22")]);
		await DrainAsync(relay);

		Assert.Equal([Client], server.Addresses.Asked);
	}

	[Fact]
	[Trait("Case", "TC-PROXY-007")]
	public async Task ForgedHeaderFromADirectPeer_IsDroppedWithNothingSent()
	{
		await using RelayedServer server = RelayedServer.Behind(Relay);
		await server.StartAsync(Token);

		await using InMemoryCarrier direct = server.Connect(new IPEndPoint(IPAddress.Parse("10.0.0.2"), 40000));
		await SendAsync(direct, (byte[])[.. ProxyHeader.Version1(), .. Encoding.ASCII.GetBytes(IDENTIFICATION)]);

		Assert.Empty(await ReadAllAsync(direct));
		Assert.Empty(server.Addresses.Asked);
	}

	// Until the header is there, a connection holds a place among the unauthenticated, and only for so long.
	[Fact]
	[Trait("Case", "TC-PROXY-008")]
	public async Task StalledHeader_HoldsAPlaceOnlyUntilTheTimeLimit()
	{
		await using RelayedServer server = RelayedServer.Behind(
			Relay,
			static builder => builder.UpdateDefenceOptions(RelayedServer.OWNER, static defence => defence.MaximumUnauthenticatedConnections = 1),
			_time);
		await server.StartAsync(Token);
		await using InMemoryCarrier stalled = server.Connect(Relay);
		await SendAsync(stalled, ProxyHeader.Version1().AsMemory(0, 10));

		await using InMemoryCarrier over = await DialAsync(server, ProxyHeader.Version1());
		Assert.Empty(await ReadAllAsync(over));

		Task<byte[]> dropped = ReadAllAsync(stalled);

		while (!dropped.IsCompleted)
		{
			_time.Advance(TimeSpan.FromSeconds(1));
			await Task.Delay(TimeSpan.FromMilliseconds(10), Token);
		}

		Assert.Empty(await dropped);
		await using InMemoryCarrier next = await DialAsync(server, ProxyHeader.Version1());
		Assert.StartsWith("SSH-2.0-", await ReadLineAsync(next), StringComparison.Ordinal);
	}

	[Fact]
	[Trait("Case", "TC-PROXY-008")]
	public async Task ServerStop_EndsAConnectionThatIsStillWithoutItsHeader()
	{
		await using RelayedServer server = RelayedServer.Behind(Relay, time: _time);
		await server.StartAsync(Token);
		await using InMemoryCarrier stalled = server.Connect(Relay);
		await SendAsync(stalled, ProxyHeader.Version1().AsMemory(0, 10));

		// A stop can only end what the server has taken: the listener of this test keeps what is still waiting open.
		while (server.Connections.Count == 0)
		{
			await Task.Delay(TimeSpan.FromMilliseconds(10), Token);
		}

		await server.StopAtOnceAsync().WaitAsync(Token);

		Assert.Empty(await ReadAllAsync(stalled));
		Assert.Empty(server.Connections);
	}

	/// <summary>Reads everything until the server closes.</summary>
	private async Task<byte[]> ReadAllAsync(InMemoryCarrier carrier)
	{
		using MemoryStream received = new();

		try
		{
			await carrier.Stream.CopyToAsync(received, Token);
		}
		catch (IOException)
		{
			// A carrier the server broke is closed too.
		}

		return received.ToArray();
	}

	/// <summary>Reads the identification and the disconnect message that refuses the connection.</summary>
	private async Task<SshDisconnectReason> ReadRefusalAsync(InMemoryCarrier carrier)
	{
		Assert.StartsWith("SSH-2.0-", await ReadLineAsync(carrier), StringComparison.Ordinal);

		// Length, padding length, message number and reason (RFC 4253 sections 6 and 11.1).
		byte[] start = new byte[10];
		await carrier.Stream.ReadExactlyAsync(start, Token);
		Assert.Equal(1, start[5]);

		return (SshDisconnectReason)BinaryPrimitives.ReadInt32BigEndian(start.AsSpan(6));
	}
}
