// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

using GoldBull.Ssh.Client.Features;
using GoldBull.Ssh.TestKit.InMemory;
using GoldBull.Ssh.TestKit.Peers;
using GoldBull.Ssh.Tunnels.X11.Doubles;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Tunnels.X11;

// The first message of an X client, built here as "Connection Setup" in Appendix B of the X Window System Protocol (X
// Version 11, Release 7.7) lays it out: the byte order, an unused byte, the two protocol versions, the lengths of the
// authorization name and data, two unused bytes, then the name and the data, each padded to a multiple of four.
public sealed partial class X11Tests
{
	private const string COOKIE_PROTOCOL = "MIT-MAGIC-COOKIE-1";

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-X11SETUP-001")]
	public async Task ProgramWithTheSubstituteCookie_ReachesTheDisplayWithTheRealOne(bool bigEndian)
	{
		await using X11PeerHost host = new();
		await using X11Client client = new(host.Connector);
		DisplayDouble display = new();
		(_, ISshConnection server, _) = await ForwardAsync(host, client, display);
		byte[] fake = FakeCookie(host);
		await using ISshChannel channel = await X11PeerHost.OpenX11Async(server, Token);
		byte[] requests = "the first requests"u8.ToArray();

		await WriteAsync(channel.Stream, [.. Setup(bigEndian, fake), .. requests]);
		await using InMemoryCarrier far = await display.AcceptAsync(Token);

		byte[] expected = [.. Setup(bigEndian, DisplayDouble.RealCookie), .. requests];
		Assert.Equal(expected, await ReadAsync(far.Stream, expected.Length));
	}

	[Theory]
	[InlineData("cookie")]
	[InlineData("protocol")]
	[InlineData("shorter cookie")]
	[InlineData("byte order")]
	[Trait("Case", "TC-X11SETUP-002")]
	public async Task ProgramWithoutTheSubstituteCookie_IsClosedBeforeTheDisplayHearsOfIt(string fault)
	{
		await using X11PeerHost host = new();
		await using X11Client client = new(host.Connector);
		DisplayDouble display = new();
		(_, ISshConnection server, _) = await ForwardAsync(host, client, display);
		byte[] fake = FakeCookie(host);
		await using ISshChannel channel = await X11PeerHost.OpenX11Async(server, Token);
		byte[] setup = fault switch
		{
			"cookie" => Setup(bigEndian: false, DisplayDouble.RealCookie),
			"protocol" => Setup(bigEndian: false, fake, "XDM-AUTHORIZATION-1"),
			"shorter cookie" => Setup(bigEndian: false, fake[..15]),
			_ => [0x78, .. Setup(bigEndian: false, fake).AsSpan(1)],
		};

		await WriteAsync(channel.Stream, setup);

		await channel.Closed.WaitAsync(Token);
		Assert.Equal(0, display.Connections);
	}

	[Theory]
	[InlineData(5)]
	[InlineData(12)]
	[InlineData(47)]
	[Trait("Case", "TC-X11SETUP-003")]
	public async Task ChannelThatEndsInsideTheSetup_LeavesTheDisplayUntouched(int sent)
	{
		await using X11PeerHost host = new();
		await using X11Client client = new(host.Connector);
		DisplayDouble display = new();
		(_, ISshConnection server, _) = await ForwardAsync(host, client, display);
		byte[] setup = Setup(bigEndian: false, FakeCookie(host));
		ISshChannel channel = await X11PeerHost.OpenX11Async(server, Token);
		Assert.True(sent < setup.Length);

		await WriteAsync(channel.Stream, setup[..sent]);
		await channel.CompleteWritesAsync(Token);

		await channel.Closed.WaitAsync(Token);
		Assert.Equal(0, display.Connections);
	}

	// Only the fixed part is sent and the channel is left open, so it is the lengths alone that close it.
	[Theory]
	[InlineData(ushort.MaxValue, 16)]
	[InlineData(18, ushort.MaxValue)]
	[InlineData(500, 520)]
	[Trait("Case", "TC-X11SETUP-004")]
	public async Task LengthsBeyondOneKibibyte_CloseTheChannelAtOnce(int nameLength, int dataLength)
	{
		await using X11PeerHost host = new();
		await using X11Client client = new(host.Connector);
		DisplayDouble display = new();
		(_, ISshConnection server, _) = await ForwardAsync(host, client, display);
		await using ISshChannel channel = await X11PeerHost.OpenX11Async(server, Token);
		byte[] header = Header(bigEndian: false, nameLength, dataLength);

		await WriteAsync(channel.Stream, header);

		await channel.Closed.WaitAsync(Token);
		Assert.Equal(0, display.Connections);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-X11SETUP-005")]
	public async Task SetupThatArrivesOneByteAtATime_IsStillCheckedAndReplaced(bool bigEndian)
	{
		await using X11PeerHost host = new();
		await using X11Client client = new(host.Connector);
		DisplayDouble display = new();
		(_, ISshConnection server, _) = await ForwardAsync(host, client, display);
		byte[] setup = Setup(bigEndian, FakeCookie(host));
		await using ISshChannel channel = await X11PeerHost.OpenX11Async(server, Token);

		foreach (byte one in setup)
		{
			await WriteAsync(channel.Stream, [one]);
		}

		await using InMemoryCarrier far = await display.AcceptAsync(Token);

		byte[] expected = Setup(bigEndian, DisplayDouble.RealCookie);
		Assert.Equal(expected, await ReadAsync(far.Stream, expected.Length));
	}

	[Fact]
	[Trait("Case", "TC-X11SETUP-006")]
	public async Task TrafficAfterTheSetup_ArrivesUnchangedInBothDirections()
	{
		await using X11PeerHost host = new();
		await using X11Client client = new(host.Connector);
		DisplayDouble display = new();
		(_, ISshConnection server, _) = await ForwardAsync(host, client, display);
		await using ISshChannel channel = await X11PeerHost.OpenX11Async(server, Token);
		byte[] setup = Setup(bigEndian: false, FakeCookie(host));
		await WriteAsync(channel.Stream, setup);
		await using InMemoryCarrier far = await display.AcceptAsync(Token);
		await ReadAsync(far.Stream, setup.Length);
		byte[] requests = RandomNumberGenerator.GetBytes(1024 * 1024);
		byte[] replies = RandomNumberGenerator.GetBytes(1024 * 1024);

		Task<byte[]> asked = ReadAsync(far.Stream, requests.Length);
		Task<byte[]> answered = ReadAsync(channel.Stream, replies.Length);
		await Task.WhenAll(WriteAsync(channel.Stream, requests), WriteAsync(far.Stream, replies));

		Assert.Equal(requests, await asked);
		Assert.Equal(replies, await answered);
	}

	[Fact]
	[Trait("Case", "TC-X11SETUP-007")]
	public async Task NoLogRecordOrAuditEvent_HoldsEitherCookie()
	{
		using LogRecorder log = new();
		AuditRecorder audit = new();
		await using X11Server server = await X11Server.StartAsync(permitted: true, Token, log: log, audit: audit);
		await using X11Client client = new(
			server.Connector,
			configure: builder => builder.ConfigureGovernance(governance => governance.AddAuditSink(X11Client.OWNER, "test", audit)),
			log: log);
		DisplayDouble display = new();
		(ISshServerSession session, _) = await StartShellAsync(server, client, display);
		byte[] fake = session.Channel.GetX11Forwarding()!.Cookie.ToArray();

		await using InMemoryCarrier program = server.Listeners.Connect(new SshForwardingEndpoint("127.0.0.1", 40000));
		byte[] setup = Setup(bigEndian: false, fake);
		await WriteAsync(program.Stream, setup);
		await using InMemoryCarrier far = await display.AcceptAsync(Token);
		await ReadAsync(far.Stream, setup.Length);
		byte[] wrong = RandomNumberGenerator.GetBytes(16);
		await using InMemoryCarrier stranger = server.Listeners.Connect(new SshForwardingEndpoint("127.0.0.1", 40001));
		await WriteAsync(stranger.Stream, Setup(bigEndian: false, wrong));
		Assert.Empty(await ReadToEndAsync(stranger.Stream));
		Assert.Equal(1, display.Connections);

		Assert.Contains(log.Lines, line => line.StartsWith("17200 ", StringComparison.Ordinal));
		Assert.NotEmpty(audit.Events);
		string[] said = [.. log.Lines, .. audit.Events];

		foreach (byte[] secret in new[] { DisplayDouble.RealCookie, fake, wrong })
		{
			Assert.All(said, line =>
			{
				Assert.DoesNotContain(Convert.ToHexString(secret), line, StringComparison.OrdinalIgnoreCase);
				Assert.DoesNotContain(Convert.ToBase64String(secret), line, StringComparison.Ordinal);
				Assert.DoesNotContain(Encoding.Latin1.GetString(secret), line, StringComparison.Ordinal);
			});
		}
	}

	[Fact]
	[Trait("Case", "TC-X11SETUP-008")]
	public async Task ClosedSession_RefusesNewProgramsAndKeepsTheOpenOne()
	{
		await using X11PeerHost host = new();
		await using X11Client client = new(host.Connector);
		DisplayDouble display = new();
		(_, ISshConnection server, ISshChannel session) = await ForwardAsync(host, client, display);
		byte[] setup = Setup(bigEndian: false, FakeCookie(host));
		await using ISshChannel channel = await X11PeerHost.OpenX11Async(server, Token);
		await WriteAsync(channel.Stream, setup);
		await using InMemoryCarrier far = await display.AcceptAsync(Token);
		await ReadAsync(far.Stream, setup.Length);

		await session.DisposeAsync();
		await session.Closed.WaitAsync(Token);

		await AssertRefusedAsync(server, SshChannelOpenFailureReason.AdministrativelyProhibited);
		await WriteAsync(channel.Stream, "still here"u8.ToArray());
		Assert.Equal("still here"u8.ToArray(), await ReadAsync(far.Stream, 10));
	}

	// A local account of the server can connect and say nothing, as often as it likes.
	[Fact]
	[Trait("Case", "TC-X11-026")]
	public async Task SilentPrograms_NeverReachTheDisplayAndAreClosed()
	{
		await using X11PeerHost host = new();
		await using X11Client client = new(
			host.Connector,
			configure: builder => builder.Services.Configure<SshLimits>(limits => limits.ForwardingConnectTimeout = TimeSpan.FromSeconds(1)));
		DisplayDouble display = new();
		(_, ISshConnection server, _) = await ForwardAsync(host, client, display);
		List<ISshChannel> silent = [];

		for (int index = 0; index < 8; index++)
		{
			silent.Add(await X11PeerHost.OpenX11Async(server, Token));
		}

		await Task.WhenAll(silent.Select(static channel => channel.Closed)).WaitAsync(Token);

		Assert.Equal(0, display.Connections);
	}

	private static byte[] FakeCookie(X11PeerHost host) => Convert.FromHexString(CookieOf(Assert.Single(host.Requests)));

	private static byte[] Header(bool bigEndian, int nameLength, int dataLength)
	{
		byte[] header = new byte[12];
		header[0] = bigEndian ? (byte)0x42 : (byte)0x6C;
		Write(header.AsSpan(2), 11);
		Write(header.AsSpan(6), nameLength);
		Write(header.AsSpan(8), dataLength);

		return header;

		void Write(Span<byte> at, int value)
		{
			if (bigEndian)
			{
				BinaryPrimitives.WriteUInt16BigEndian(at, (ushort)value);
			}
			else
			{
				BinaryPrimitives.WriteUInt16LittleEndian(at, (ushort)value);
			}
		}
	}

	private static byte[] Setup(bool bigEndian, byte[] data, string protocol = COOKIE_PROTOCOL)
	{
		byte[] name = Encoding.ASCII.GetBytes(protocol);

		return [.. Header(bigEndian, name.Length, data.Length), .. Padded(name), .. Padded(data)];

		static byte[] Padded(byte[] value) => [.. value, .. new byte[(4 - (value.Length % 4)) % 4]];
	}

	private async Task WriteAsync(Stream stream, byte[] bytes)
	{
		await stream.WriteAsync(bytes, Token);
		await stream.FlushAsync(Token);
	}

	private async Task<byte[]> ReadAsync(Stream stream, int length)
	{
		byte[] bytes = new byte[length];
		await stream.ReadExactlyAsync(bytes, Token);

		return bytes;
	}

	private async Task<byte[]> ReadToEndAsync(Stream stream)
	{
		using MemoryStream all = new();
		await stream.CopyToAsync(all, Token);

		return all.ToArray();
	}
}
