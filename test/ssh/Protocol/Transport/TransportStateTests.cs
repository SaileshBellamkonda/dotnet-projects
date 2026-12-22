// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Protocol.Doubles;

namespace GoldBull.Ssh.Protocol.Transport;

/// <summary>Services, message numbers and messages that arrive in the wrong state (RFC 4253 sections 10 and 11).</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Trait("Category", "Pending")]
public sealed class TransportStateTests
{
	private const string SERVICE = "ssh-userauth";

	[Fact]
	[Trait("Case", "TC-TRANSPORT-015")]
	public void TransportMessages_HaveTheirNumbers()
	{
		SshKeyExchangeInit init = SshKeyExchangeInit.Create(TestRegistry.Default(), new FakeRandom());
		SshExtensionInfo extensions = new() { Extensions = new Dictionary<string, ReadOnlyMemory<byte>>() };
		byte[][] payloads =
		[
			SshTransportMessages.Disconnect(SshDisconnectReason.ByApplication),
			SshTransportMessages.Ignore([]),
			SshTransportMessages.Unimplemented(1),
			SshTransportMessages.Debug(false, "text"),
			SshTransportMessages.ServiceRequest(SERVICE),
			SshTransportMessages.ServiceAccept(SERVICE),
			extensions.ToPayload(),
			SshTransportMessages.NewCompress(),
			init.ToPayload(),
			SshTransportMessages.NewKeys(),
		];

		Assert.Equal([1, 2, 3, 4, 5, 6, 7, 8, 20, 21], payloads.Select(static payload => (int)payload[0]));
	}

	[Fact]
	[Trait("Case", "TC-TRANSPORT-048")]
	public async Task PermittedService_IsAccepted()
	{
		await using PeerSession session = new();
		await using SshTransport transport = await session.ConnectServerAsync();
		ValueTask<string> accepted = transport.AcceptServiceAsync(session.Token);
		await session.SendAsync(Service(SshMessageNumbers.SERVICE_REQUEST, SERVICE));

		Assert.Equal(Service(SshMessageNumbers.SERVICE_ACCEPT, SERVICE), await session.ReadAsync());
		Assert.Equal(SERVICE, await accepted);
	}

	[Theory]
	[InlineData("ssh-nothing")]
	[InlineData("svc@example.com")]
	[Trait("Case", "TC-TRANSPORT-049")]
	public Task UnknownService_IsNotAvailable(string service) => AssertNotAvailableAsync(PeerSession.ServerOptions(), service);

	[Fact]
	[Trait("Case", "TC-TRANSPORT-050")]
	public Task RefusedService_IsNotAvailable()
	{
		SshServerTransportOptions options = PeerSession.ServerOptions();
		options.ServicePolicy = static _ => false;

		return AssertNotAvailableAsync(options, SERVICE);
	}

	[Fact]
	[Trait("Case", "TC-TRANSPORT-051")]
	public async Task AcceptForAnotherService_EndsTheConnection()
	{
		await using PeerSession session = new();
		await using SshTransport transport = await session.ConnectClientAsync();
		ValueTask requested = transport.RequestServiceAsync(SERVICE, session.Token);
		await session.ExpectAsync(SshMessageNumbers.SERVICE_REQUEST);
		await session.SendAsync(Service(SshMessageNumbers.SERVICE_ACCEPT, "ssh-connection"));

		await session.ExpectDisconnectAsync(SshDisconnectReason.ProtocolError);
		await Assert.ThrowsAsync<SshDisconnectedException>(async () => await requested);
	}

	[Theory]
	[InlineData(SshMessageNumbers.SERVICE_REQUEST)]
	[InlineData(SshMessageNumbers.NEWKEYS)]
	[Trait("Case", "TC-TRANSPORT-052")]
	public async Task MessageInTheWrongState_IsAProtocolError(byte message)
	{
		await using PeerSession session = new();
		_ = session.StartServer();
		await session.ExchangeIdentificationAsync();
		await session.ExchangeKexInitAsync();
		await session.SendAsync(message == SshMessageNumbers.NEWKEYS ? [message] : Service(message, SERVICE));

		await session.ExpectDisconnectAsync(SshDisconnectReason.ProtocolError);
	}

	[Fact]
	[Trait("Case", "TC-TRANSPORT-059")]
	public async Task UnknownMessages_AfterAuthentication_AreUnimplemented()
	{
		await using PeerSession session = new();
		await using SshTransport transport = await session.ConnectServerAsync();
		await transport.SendAsync(new SshMessage(SshMessageNumbers.USERAUTH_SUCCESS, default), session.Token);
		await session.ExpectAsync(SshMessageNumbers.USERAUTH_SUCCESS);

		foreach (byte message in (byte[])[9, 192, 255])
		{
			await session.SendAsync([message, 1, 2, 3]);
		}

		Assert.Equal(3u, await session.ExpectUnimplementedAsync());
		Assert.Equal(4u, await session.ExpectUnimplementedAsync());
		Assert.Equal(5u, await session.ExpectUnimplementedAsync());
		Assert.False(transport.Closed.IsCompleted);
	}

	[Fact]
	[Trait("Case", "TC-TRANSPORT-059")]
	public async Task UnknownMessage_BeforeAuthentication_IsAProtocolError()
	{
		await using PeerSession session = new();
		await using SshTransport transport = await session.ConnectServerAsync();
		await session.SendAsync([192, 1, 2, 3]);

		await session.ExpectDisconnectAsync(SshDisconnectReason.ProtocolError);
	}

	private static byte[] Service(byte message, string name) => new PeerDataWriter().WriteByte(message).WriteString(name).ToArray();

	private static async Task AssertNotAvailableAsync(SshServerTransportOptions options, string service)
	{
		await using PeerSession session = new();
		await using SshTransport transport = await session.ConnectServerAsync(options);
		ValueTask<string> accepted = transport.AcceptServiceAsync(session.Token);
		await session.SendAsync(Service(SshMessageNumbers.SERVICE_REQUEST, service));

		PeerDataReader disconnect = new(await session.ExpectAsync(SshMessageNumbers.DISCONNECT));
		disconnect.ReadByte();
		Assert.Equal((uint)SshDisconnectReason.ServiceNotAvailable, disconnect.ReadUInt32());
		Assert.NotEmpty(disconnect.ReadText());
		await Assert.ThrowsAsync<SshDisconnectedException>(async () => await accepted);
	}
}
