// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;

using GoldBull.Ssh.Carriers.Proxy;
using GoldBull.Ssh.Carriers.ProxyProtocol;
using GoldBull.Ssh.Resume;
using GoldBull.Ssh.Resume.Server;
using GoldBull.Ssh.Tunnels.HttpConnect;
using GoldBull.Ssh.Tunnels.Socks5;
using GoldBull.Ssh.Tunnels.X11;

namespace GoldBull.Ssh.Fuzz;

/// <summary>
/// What is read from a connection before it is bridged to SSH: SOCKS5 (RFC 1928, RFC 1929) and HTTP CONNECT (RFC 9110
/// section 9.3.6) from a client of a tunnel and from a proxy, the PROXY protocol header, the X11 connection setup and
/// the records of a resumable session.
/// </summary>
public sealed class TunnelFuzzTests
{
	private const string CONNECT = "CONNECT host.example:22 HTTP/1.1\r\nHost: host.example:22\r\nProxy-Authorization: Basic YWxpY2U6c2VjcmV0\r\n\r\n";

	[Fact]
	public async Task Socks5FromATunnelClient()
	{
		byte[] domain = Seeds.Join([5, 1, 0, 5, 1, 0, 3, 12], Seeds.Utf8("host.example"), [0, 22]);

		await Fuzzer.RunAsync(
			[domain, [5, 1, 0, 5, 1, 0, 1, 127, 0, 0, 1, 0, 22], Seeds.Join([5, 1, 0, 5, 1, 0, 4], new byte[16], [0, 22])],
			static async (input, token) =>
			{
				await using Duplex client = new(input);
				_ = await SshSocks5Handshake.ReadAsync(client, [], TimeProvider.System, token);
			},
			20_000,
			typeof(IOException));

		SshSocks5PasswordAuthenticator password = new(static (_, _, _) => ValueTask.FromResult(true));

		await Fuzzer.RunAsync(
			[Seeds.Join([5, 1, 2, 1, 5], Seeds.Utf8("alice"), [6], Seeds.Utf8("secret"), [5, 1, 0, 1, 10, 0, 0, 1, 0, 80])],
			async (input, token) =>
			{
				await using Duplex client = new(input);
				_ = await SshSocks5Handshake.ReadAsync(client, [password], NoDelay.Instance, token);
			},
			5_000,
			typeof(IOException));
	}

	[Fact]
	public async Task HttpConnectFromATunnelClient()
	{
		SshHttpConnectSettings settings = SshHttpConnectSettings.Of(new SshHttpConnectForwardingOptions());

		await Fuzzer.RunAsync(
			[Seeds.Utf8(CONNECT), Seeds.Utf8("CONNECT [2001:db8::1]:443 HTTP/1.1\r\nHost: [2001:db8::1]:443\r\n\r\nearly")],
			async (input, token) =>
			{
				await using Duplex client = new(input);
				_ = await SshHttpConnectHandshake.ReadAsync(client, settings, token);
			},
			20_000,
			typeof(IOException));
		await Fuzzer.RunAsync(
			[Seeds.Utf8(CONNECT)],
			static input => _ = SshHttpConnectRequest.Parse(input),
			20_000);
	}

	[Fact]
	public Task HttpAnswerOfAProxy() => Fuzzer.RunAsync(
		[
			Seeds.Utf8("HTTP/1.1 100 Continue\r\n\r\nHTTP/1.1 200 Connection established\r\nVia: proxy\r\n\r\n"),
			Seeds.Utf8("HTTP/1.1 407 Proxy Authentication Required\r\nProxy-Authenticate: Basic realm=\"proxy\"\r\n\r\n"),
		],
		static async (input, token) =>
		{
			await using Duplex proxy = new(input);
			_ = await SshHttpConnectResponse.ReadAsync(proxy, 8192, token);
		},
		20_000,
		typeof(IOException));

	[Fact]
	public Task Socks5AnswerOfAProxy() => Fuzzer.RunAsync(
		[
			[5, 2, 1, 0, 5, 0, 0, 1, 127, 0, 0, 1, 4, 0],
			Seeds.Join([5, 0, 5, 0, 0, 3, 5], Seeds.Utf8("proxy"), [4, 0]),
			Seeds.Join([5, 0, 5, 0, 0, 4], new byte[16], [4, 0]),
		],
		static async (input, token) =>
		{
			SshSocks5CarrierConnector connector = new(
				new SshSocks5ProxyOptions { Proxy = new DnsEndPoint("proxy.example", 1080), Credential = new NetworkCredential("alice", "secret") },
				new Connector(input));
			await using ISshCarrier carrier = await connector.ConnectAsync(new DnsEndPoint("host.example", 22), token);
		},
		10_000,
		typeof(SshException));

	[Fact]
	public Task ProxyProtocolHeader() => Fuzzer.RunAsync(
		[
			Seeds.Utf8("PROXY TCP4 192.0.2.1 198.51.100.1 50000 22\r\n"),
			Seeds.Utf8("PROXY TCP6 2001:db8::1 2001:db8::2 50000 22\r\n"),
			Seeds.Utf8("PROXY UNKNOWN\r\n"),
			Binary(0x21, 0x11, [192, 0, 2, 1, 198, 51, 100, 1, 0xc3, 0x50, 0, 22]),
			Binary(0x21, 0x21, Seeds.Join(new byte[32], [0xc3, 0x50, 0, 22, 4, 0, 1, 0])),
			Binary(0x20, 0x00, []),
		],
		static async (input, token) =>
		{
			await using Duplex client = new(input);
			_ = await SshProxyProtocolHeader.ReadAsync(client, 512, token);
		},
		20_000,
		typeof(SshException),
		typeof(IOException));

	[Theory]
	[InlineData((byte)0x42)]
	[InlineData((byte)0x6c)]
	public Task X11ConnectionSetup(byte order)
	{
		byte[] Number(ushort value) => order == 0x42 ? [(byte)(value >> 8), (byte)value] : [(byte)value, (byte)(value >> 8)];

		return Fuzzer.RunAsync(
			[Seeds.Join([order, 0], Number(11), Number(0), Number(18), Number(16), [0, 0], Seeds.Utf8("MIT-MAGIC-COOKIE-1\0\0"), new byte[16])],
			static async (input, token) =>
			{
				await using Duplex program = new(input);

				if (await SshX11Setup.ReadAsync(program, token) is { } setup)
				{
					_ = setup.ProtocolName.Length + setup.ProtocolData.Length;
				}
			},
			20_000);
	}

	[Fact]
	public async Task ResumableSessionRecords()
	{
		byte[] secret = new byte[32];

		await Fuzzer.RunAsync(
			[SshResumeWire.New(65536), SshResumeWire.Attach([secret, secret], secret, 1234)],
			static input => _ = SshResumeOpen.Parse(input),
			20_000);
		await Fuzzer.RunAsync(
			[Seeds.Fields((ref writer) => writer.WriteString(secret))],
			static input => _ = SshResumeWire.Secret(input),
			5_000,
			typeof(SshException));
		await Fuzzer.RunAsync(
			[Seeds.Fields(static (ref writer) => writer.WriteUInt64(5))],
			static input => _ = SshResumeWire.ServerRead(input),
			5_000,
			typeof(SshException));
	}

	// Signature, version and command, family and transport, length, addresses (the PROXY protocol, version 2).
	private static byte[] Binary(byte command, byte family, byte[] addresses) => Seeds.Join(
		[0x0d, 0x0a, 0x0d, 0x0a, 0x00, 0x0d, 0x0a, 0x51, 0x55, 0x49, 0x54, 0x0a, command, family, (byte)(addresses.Length >> 8), (byte)addresses.Length],
		addresses);

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The connector's caller disposes the carrier it is given.")]
	private sealed class Connector(byte[] reply) : ISshCarrierConnector
	{
		public ValueTask<ISshCarrier> ConnectAsync(EndPoint target, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<ISshCarrier>(new Duplex(reply));
	}
}
