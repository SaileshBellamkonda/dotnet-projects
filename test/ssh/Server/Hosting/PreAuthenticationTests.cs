// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Text;

using GoldBull.Ssh.Server.Doubles;

namespace GoldBull.Ssh.Server.Hosting;

[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PreAuthenticationTests : IDisposable
{
	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public PreAuthenticationTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(20));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	[Fact]
	[Trait("Case", "TC-SERVER-005")]
	public async Task Accept_AboveTheUnauthenticatedLimits_DropsTheExcessOnly()
	{
		await using ServerHost host = await ServerHost.StartAsync(Token, configure: builder => builder.UpdateDefenceOptions(ServerHost.OWNER, defence =>
		{
			defence.MaximumUnauthenticatedConnections = 2;
			defence.MaximumUnauthenticatedPerSource = 1;
		}));
		await using InMemoryCarrier held = host.Listener.Connect(From("192.0.2.1"));

		await using InMemoryCarrier sameSource = host.Listener.Connect(From("192.0.2.1"));
		AssertNoKeyExchange(await Waiting.UntilDroppedAsync(sameSource, Token));

		await using ClientPeer admitted = await ClientPeer.LoginAsync(host.Listener.Connect(From("192.0.2.2")), Token);
		Assert.Equal("ok", await admitted.RunAsync("ok", Token));

		await using InMemoryCarrier secondHeld = host.Listener.Connect(From("192.0.2.3"));
		await using InMemoryCarrier overTotal = host.Listener.Connect(From("192.0.2.4"));
		AssertNoKeyExchange(await Waiting.UntilDroppedAsync(overTotal, Token));

		await using ClientPeer first = await ClientPeer.LoginAsync(held, Token);
		await using ClientPeer second = await ClientPeer.LoginAsync(secondHeld, Token);
		Assert.Equal("held", await first.RunAsync("held", Token));
		Assert.Equal("second", await second.RunAsync("second", Token));
	}

	[Fact]
	[Trait("Case", "TC-SERVER-006")]
	[Trait("Category", "Pending")]
	public async Task Accept_AllowedAndDeniedAddress_IsRefusedBeforeKeyExchange()
	{
		await using ServerHost host = await ServerHost.StartAsync(Token, configure: builder => builder.UpdateDefenceOptions(ServerHost.OWNER, defence =>
		{
			defence.AllowedNetworks.Add("192.0.2.0/24");
			defence.DeniedNetworks.Add("192.0.2.7/32");
		}));

		await using InMemoryCarrier denied = host.Listener.Connect(From("192.0.2.7"));
		AssertNoKeyExchange(await Waiting.UntilDroppedAsync(denied, Token));

		await using ClientPeer allowed = await ClientPeer.LoginAsync(host.Listener.Connect(From("192.0.2.8")), Token);
		Assert.Equal("ok", await allowed.RunAsync("ok", Token));
	}

	[Fact]
	[Trait("Case", "TC-SERVER-007")]
	public async Task ChannelOpen_BeforeAuthentication_Disconnects()
	{
		await using ServerHost host = await ServerHost.StartAsync(Token);
		await using ClientPeer client = await ClientPeer.HandshakeAsync(host.Listener.Connect(), Token);
		byte[] open = new PeerDataWriter().WriteString("session").WriteUInt32(0).WriteUInt32(65536).WriteUInt32(32768).ToArray();

		await client.Transport.SendAsync(new SshMessage(SshMessageNumbers.CHANNEL_OPEN, open), Token);

		await Assert.ThrowsAsync<SshDisconnectedException>(async () => await client.ReceiveAsync(Token));
		Assert.Empty(host.Commands.Started);
	}

	[Fact]
	[Trait("Case", "TC-SERVER-021")]
	[Trait("Category", "Pending")]
	public async Task Authentication_NeverDoneOrRepeatedlyFailed_IsCutOffAndTheSourceLockedOut()
	{
		ManualTimeProvider time = new();
		await using ServerHost host = await ServerHost.StartAsync(Token, timeProvider: time);

		await using ClientPeer idle = await ClientPeer.HandshakeAsync(host.Listener.Connect(From("192.0.2.20")), Token);
		Task<SshDisconnectedException> cutOff = Assert.ThrowsAsync<SshDisconnectedException>(async () => await idle.ReceiveAsync(Token));
		await Waiting.AdvanceUntilAsync(time, cutOff, TimeSpan.FromMinutes(1), Token);

		for (int i = 0; i < 10; i++)
		{
			await using ClientPeer guess = await ClientPeer.HandshakeAsync(host.Listener.Connect(From("192.0.2.21")), Token);
			Assert.False(await guess.TryPasswordAsync(ClientPeer.USER, "wrong", Token));
		}

		await using InMemoryCarrier locked = host.Listener.Connect(From("192.0.2.21"));
		string refusal = await Waiting.UntilDroppedAsync(locked, Token);
		AssertNoKeyExchange(refusal);
		Assert.Equal(SshDisconnectReason.HostNotAllowedToConnect, RefusalReason(refusal));
		await using ClientPeer other = await ClientPeer.LoginAsync(host.Listener.Connect(From("192.0.2.22")), Token);

		time.Advance(TimeSpan.FromMinutes(15) + TimeSpan.FromSeconds(1));

		await using ClientPeer again = await ClientPeer.LoginAsync(host.Listener.Connect(From("192.0.2.21")), Token);
		Assert.Equal("ok", await again.RunAsync("ok", Token));
	}

	private static IPEndPoint From(string address) => new(IPAddress.Parse(address), 50000);

	// Key exchange names travel in the clear and each names its hash, so none may appear.
	private static void AssertNoKeyExchange(string received) => Assert.DoesNotContain("-sha", received, StringComparison.Ordinal);

	// A refusal is the identification line and one unencrypted disconnect packet (RFC 4253 sections 6 and 11.1): four
	// bytes of length, one of padding length, the message number and the reason.
	private static SshDisconnectReason RefusalReason(string received)
	{
		Assert.StartsWith("SSH-2.0-", received, StringComparison.Ordinal);
		byte[] packet = Encoding.Latin1.GetBytes(received[(received.IndexOf('\n', StringComparison.Ordinal) + 1)..]);
		Assert.True(packet.Length >= 10, "No disconnect message followed the identification line.");
		Assert.Equal(SshMessageNumbers.DISCONNECT, packet[5]);

		return (SshDisconnectReason)BinaryPrimitives.ReadUInt32BigEndian(packet.AsSpan(6));
	}
}
