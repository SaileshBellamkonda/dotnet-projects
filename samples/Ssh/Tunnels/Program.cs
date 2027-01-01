// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Net.Sockets;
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
await using EchoServer echo = new();

SshAuthorizedKeysFile authorizedKeys = new(folder.File("authorized_keys"));
await authorizedKeys.AddAsync("deploy", new SshAuthorizedKey { Key = userKey.PublicKey }, cancellationToken);

// Two servers: the client reaches the second one through the first.
await using SampleServer jump = await StartServerAsync(jumpHostKey);
await using SampleServer target = await StartServerAsync(targetHostKey);

SshKnownHostsFile knownHosts = await SampleHosts.TrustAsync(folder.File("known_hosts"), (jump.Port, jumpHostKey), (target.Port, targetHostKey));
await using ServiceProvider services = SampleHosts.BuildClient(builder =>
{
	builder.ConfigureAuthentication(authentication => authentication.UseKnownHostStore(SampleHosts.OWNER, knownHosts));
	builder.ConfigureForwarding(forwarding => forwarding.AddTcpForwarding(SampleHosts.OWNER));
});
ISshClient client = services.GetRequiredService<ISshClient>();
SshForwardingEndpoint database = new(SampleHosts.ADDRESS, echo.Port);

await using (ISshConnection connection = await client.ConnectAsync(SampleHosts.Identity(jump.Port, "deploy", userKey), cancellationToken))
{
	// Local forwarding: the client listens, the server connects.
	await using (SshTcpForwarding local = await connection.ForwardLocalTcpAsync(database, cancellationToken: cancellationToken))
	{
		Console.WriteLine($"Local forwarding: client port {local.Binding.Port} leads to the echo server.");
		await SayAsync(local.Binding.Port, "through local forwarding");
	}

	// Remote forwarding: the server listens, the client connects.
	await using (SshTcpForwarding remote = await connection.ForwardRemoteTcpAsync(new SshForwardingEndpoint(SampleHosts.ADDRESS, 0), database, cancellationToken))
	{
		Console.WriteLine($"Remote forwarding: server port {remote.Binding.Port} leads to the echo server.");
		await SayAsync(remote.Binding.Port, "through remote forwarding");
	}

	// SOCKS5 (RFC 1928): a program names its target for each connection.
	await using SshSocks5Forwarding socks = await connection.ForwardDynamicSocks5Async(cancellationToken: cancellationToken);
	Console.WriteLine($"SOCKS5 server on port {socks.Binding.Port}.");
	await SayThroughSocksAsync(socks.Binding.Port, database.Port, "through SOCKS5");
}

// Jump host: the connection to the target runs inside a channel of the connection to the jump host.
await using (ISshConnection through = await client.ConnectThroughAsync(
	[SampleHosts.Identity(jump.Port, "deploy", userKey)],
	SampleHosts.Identity(target.Port, "deploy", userKey),
	cancellationToken: cancellationToken))
{
	Console.WriteLine("Connected to the target through the jump host.");

	await using SshTcpForwarding local = await through.ForwardLocalTcpAsync(database, cancellationToken: cancellationToken);
	await SayAsync(local.Binding.Port, "through the jump host");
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

async Task SayAsync(int port, string text)
{
	using TcpClient program = new();
	await program.ConnectAsync(IPAddress.Loopback, port, cancellationToken);
	await ExchangeAsync(program.GetStream(), text);
}

async Task SayThroughSocksAsync(int socksPort, int targetPort, string text)
{
	using TcpClient program = new();
	await program.ConnectAsync(IPAddress.Loopback, socksPort, cancellationToken);
	NetworkStream stream = program.GetStream();

	// Offer "no authentication", then ask to CONNECT to an IPv4 address (RFC 1928 sections 3 to 6).
	await stream.WriteAsync(new byte[] { 5, 1, 0 }, cancellationToken);
	byte[] method = new byte[2];
	await stream.ReadExactlyAsync(method, cancellationToken);

	byte[] request = [5, 1, 0, 1, 127, 0, 0, 1, 0, 0];
	BinaryPrimitives.WriteUInt16BigEndian(request.AsSpan(8), (ushort)targetPort);
	await stream.WriteAsync(request, cancellationToken);
	byte[] head = new byte[4];
	await stream.ReadExactlyAsync(head, cancellationToken);
	SampleHosts.Expect(head[1] == 0, "the SOCKS5 server refused the request");

	// The rest of the reply is the bound address, IPv4 (type 1) or IPv6, and its port.
	await stream.ReadExactlyAsync(new byte[head[3] == 1 ? 6 : 18], cancellationToken);
	await ExchangeAsync(stream, text);
}

async Task ExchangeAsync(NetworkStream stream, string text)
{
	byte[] sent = Encoding.UTF8.GetBytes(text);
	await stream.WriteAsync(sent, cancellationToken);
	byte[] received = new byte[sent.Length];
	await stream.ReadExactlyAsync(received, cancellationToken);
	Console.WriteLine($"  echoed: {Encoding.UTF8.GetString(received)}");
	SampleHosts.Expect(received.AsSpan().SequenceEqual(sent), "the echo differs");
}
