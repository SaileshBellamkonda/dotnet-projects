// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Text;

using GoldBull.Ssh.Client.Connections;
using GoldBull.Ssh.Forwarding;
using GoldBull.Ssh.Keys;
using GoldBull.Ssh.Server.Policy;

using Microsoft.Extensions.DependencyInjection;

using CancellationTokenSource deadline = new(TimeSpan.FromMinutes(1));
CancellationToken cancellationToken = deadline.Token;

using TempFolder folder = new();
using SshEcdsaPrivateKey jumpHostKey = SampleHosts.NewKey();
using SshEcdsaPrivateKey targetHostKey = SampleHosts.NewKey();
using SshEcdsaPrivateKey userKey = SampleHosts.NewKey();
EchoServer echo = new();
await using ConfiguredAsyncDisposable echoRelease = echo.ConfigureAwait(false);

SshAuthorizedKeysFile authorizedKeys = new(folder.File("authorized_keys"));
await authorizedKeys.AddAsync("deploy", new SshAuthorizedKey { Key = userKey.PublicKey }, cancellationToken).ConfigureAwait(false);

// Two servers: the client reaches the second one through the first.
SampleServer jump = await StartServerAsync(jumpHostKey).ConfigureAwait(false);
await using ConfiguredAsyncDisposable jumpRelease = jump.ConfigureAwait(false);
SampleServer target = await StartServerAsync(targetHostKey).ConfigureAwait(false);
await using ConfiguredAsyncDisposable targetRelease = target.ConfigureAwait(false);

SshKnownHostsFile knownHosts = await SampleHosts.TrustAsync(folder.File("known_hosts"), [(jump.Port, jumpHostKey), (target.Port, targetHostKey)], cancellationToken).ConfigureAwait(false);
ServiceProvider services = SampleHosts.BuildClient(builder =>
{
	builder.ConfigureAuthentication(authentication => authentication.UseKnownHostStore(SampleHosts.OWNER, knownHosts));
	builder.ConfigureForwarding(forwarding => forwarding.AddTcpForwarding(SampleHosts.OWNER));
});
await using ConfiguredAsyncDisposable servicesRelease = services.ConfigureAwait(false);
ISshClient client = services.GetRequiredService<ISshClient>();
SshForwardingEndpoint database = new(SampleHosts.ADDRESS, echo.Port);

ISshConnection connection = await client.ConnectAsync(SampleHosts.Identity(jump.Port, "deploy", userKey), cancellationToken).ConfigureAwait(false);
await using (connection.ConfigureAwait(false))
{
	// Local forwarding: the client listens, the server connects.
	SshTcpForwarding local = await connection.ForwardLocalTcpAsync(database, cancellationToken: cancellationToken).ConfigureAwait(false);
	await using (local.ConfigureAwait(false))
	{
		Console.WriteLine($"Local forwarding: client port {local.Binding.Port} leads to the echo server.");
		await SayAsync(local.Binding.Port, "through local forwarding", cancellationToken).ConfigureAwait(false);
	}

	// Remote forwarding: the server listens, the client connects.
	SshTcpForwarding remote = await connection.ForwardRemoteTcpAsync(new SshForwardingEndpoint(SampleHosts.ADDRESS, 0), database, cancellationToken).ConfigureAwait(false);
	await using (remote.ConfigureAwait(false))
	{
		Console.WriteLine($"Remote forwarding: server port {remote.Binding.Port} leads to the echo server.");
		await SayAsync(remote.Binding.Port, "through remote forwarding", cancellationToken).ConfigureAwait(false);
	}

	// SOCKS5 (RFC 1928): a program names its target for each connection.
	SshSocks5Forwarding socks = await connection.ForwardDynamicSocks5Async(cancellationToken: cancellationToken).ConfigureAwait(false);
	await using ConfiguredAsyncDisposable socksRelease = socks.ConfigureAwait(false);
	Console.WriteLine($"SOCKS5 server on port {socks.Binding.Port}.");
	await SayThroughSocksAsync(socks.Binding.Port, database.Port, "through SOCKS5", cancellationToken).ConfigureAwait(false);
}

// Jump host: the connection to the target runs inside a channel of the connection to the jump host.
ISshConnection through = await client.ConnectThroughAsync(
	[SampleHosts.Identity(jump.Port, "deploy", userKey)],
	SampleHosts.Identity(target.Port, "deploy", userKey),
	cancellationToken: cancellationToken).ConfigureAwait(false);
await using (through.ConfigureAwait(false))
{
	Console.WriteLine("Connected to the target through the jump host.");

	SshTcpForwarding local = await through.ForwardLocalTcpAsync(database, cancellationToken: cancellationToken).ConfigureAwait(false);
	await using ConfiguredAsyncDisposable localRelease = local.ConfigureAwait(false);
	await SayAsync(local.Binding.Port, "through the jump host", cancellationToken).ConfigureAwait(false);
}

Task<SampleServer> StartServerAsync(SshEcdsaPrivateKey hostKey) => SampleServer.StartAsync(
	builder =>
	{
		builder
			.AddHostKey(SampleHosts.OWNER, "host", hostKey)
			.ConfigureAuthentication(authentication => authentication.UseAuthorizedKeyStore(SampleHosts.OWNER, authorizedKeys))
			.AddAccessPolicy(SampleHosts.OWNER, "rules", options =>
			{
				options.Sessions.Add(new SshSessionAccessRule { Effect = SshAccessRuleEffect.Allow, Kind = SshSessionAccessKind.Login });

				// Only the loopback network may be reached or listened on.
				options.Forwarding.Add(new SshForwardingAccessRule { Effect = SshAccessRuleEffect.Allow, Operation = SshForwardingOperation.Connect, Network = "127.0.0.0/8" });
				options.Forwarding.Add(new SshForwardingAccessRule { Effect = SshAccessRuleEffect.Allow, Operation = SshForwardingOperation.Listen, Network = "127.0.0.0/8" });
			});

		builder.ConfigureForwarding(forwarding => forwarding.AddTcpForwarding(SampleHosts.OWNER));
	},
	cancellationToken);

async Task SayAsync(int port, string text, CancellationToken cancellationToken = default)
{
	using TcpClient program = new();
	await program.ConnectAsync(IPAddress.Loopback, port, cancellationToken).ConfigureAwait(false);
	await ExchangeAsync(program.GetStream(), text, cancellationToken).ConfigureAwait(false);
}

async Task SayThroughSocksAsync(int socksPort, int targetPort, string text, CancellationToken cancellationToken = default)
{
	using TcpClient program = new();
	await program.ConnectAsync(IPAddress.Loopback, socksPort, cancellationToken).ConfigureAwait(false);
	NetworkStream stream = program.GetStream();

	// Offer "no authentication", then ask to CONNECT to an IPv4 address (RFC 1928 sections 3 to 6).
	await stream.WriteAsync(new byte[] { 5, 1, 0 }, cancellationToken).ConfigureAwait(false);
	byte[] method = new byte[2];
	await stream.ReadExactlyAsync(method, cancellationToken).ConfigureAwait(false);

	byte[] request = [5, 1, 0, 1, 127, 0, 0, 1, 0, 0];
	BinaryPrimitives.WriteUInt16BigEndian(request.AsSpan(8), (ushort)targetPort);
	await stream.WriteAsync(request, cancellationToken).ConfigureAwait(false);
	byte[] head = new byte[4];
	await stream.ReadExactlyAsync(head, cancellationToken).ConfigureAwait(false);
	SampleHosts.Expect(head[1] == 0, "the SOCKS5 server refused the request");

	// The rest of the reply is the bound address, IPv4 (type 1) or IPv6, and its port.
	await stream.ReadExactlyAsync(new byte[head[3] == 1 ? 6 : 18], cancellationToken).ConfigureAwait(false);
	await ExchangeAsync(stream, text, cancellationToken).ConfigureAwait(false);
}

async Task ExchangeAsync(NetworkStream stream, string text, CancellationToken cancellationToken = default)
{
	byte[] sent = Encoding.UTF8.GetBytes(text);
	await stream.WriteAsync(sent, cancellationToken).ConfigureAwait(false);
	byte[] received = new byte[sent.Length];
	await stream.ReadExactlyAsync(received, cancellationToken).ConfigureAwait(false);
	Console.WriteLine($"  echoed: {Encoding.UTF8.GetString(received)}");
	SampleHosts.Expect(received.AsSpan().SequenceEqual(sent), "the echo differs");
}
