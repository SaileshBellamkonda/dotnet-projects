// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Sockets;
using System.Runtime.Versioning;
using System.Text;

using GoldBull.Ssh.Interop.OpenSsh;
using GoldBull.Ssh.Interop.Peers;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Interop;

/// <summary>
/// Forwarding against OpenSSH in both directions: local, remote and dynamic TCP forwarding, a jump host and agent
/// forwarding.
/// </summary>
/// <remarks>
/// <para>
/// "Local" and "remote" are as the client of a case sees them. The target of a forward is either their server, seen from
/// inside the container, or an echo service in this process.
/// </para>
/// <para>
/// Specification: RFC 4254 section 7; RFC 1928 sections 3, 4 and 6; draft-ietf-sshm-ssh-agent sections 3 and 4.
/// </para>
/// </remarks>
[Collection(nameof(OpenSshServerCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ForwardingInteropTests : IDisposable
{
	private const int LENGTH = 1024 * 1024;

	private const string LOOPBACK = "127.0.0.1";

	private readonly OpenSshServerFixture _server;
	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public ForwardingInteropTests(OpenSshServerFixture server)
	{
		ArgumentNullException.ThrowIfNull(server);
		_server = server;
		_ = server.RequireContainer();
		_timeout.CancelAfter(TimeSpan.FromMinutes(2));
	}

	private CancellationToken Token => _timeout.Token;

	// A connection to a port of this machine comes out at their server: a whole second session runs through it.
	[Fact]
	public async Task OurClient_LocalForward()
	{
		await using OurClient client = Forwarding();
		await using ISshConnection connection = await client.ConnectAsync(OpenSshServerFixture.SERVER_PORT, Token);
		await using SshTcpForwarding forward = await connection.ForwardLocalTcpAsync(
			new SshForwardingEndpoint(LOOPBACK, OpenSshServerFixture.SERVER_PORT),
			new SshForwardingEndpoint(LOOPBACK, 0),
			Token);

		await using ISshConnection through = await client.Client.ConnectAsync(client.Identity(LOOPBACK, forward.Binding.Port), Token);

		await OurClient.AssertEchoesAsync(through, LENGTH, Token);
	}

	// One direct-tcpip channel with no listener (RFC 4254 section 7.2).
	[Fact]
	public async Task OurClient_DirectChannel()
	{
		await using OurClient client = Forwarding();
		await using ISshConnection connection = await client.ConnectAsync(OpenSshServerFixture.SERVER_PORT, Token);

		await using ISshForwardedConnection channel = await connection.OpenTcpConnectionAsync(
			new SshForwardingEndpoint(LOOPBACK, OpenSshServerFixture.SERVER_PORT),
			new SshForwardingEndpoint(LOOPBACK, 40000),
			Token);

		Assert.StartsWith("SSH-2.0-", await ReadLineAsync(channel.Stream), StringComparison.Ordinal);
	}

	// Their server listens on a port it picks and sends what connects there to this process (RFC 4254 sections 7.1 and 7.2).
	[Fact]
	public async Task OurClient_RemoteForward()
	{
		await using LoopbackEcho echo = new();
		await using OurClient client = Forwarding();
		await using ISshConnection connection = await client.ConnectAsync(OpenSshServerFixture.SERVER_PORT, Token);
		await using SshTcpForwarding forward = await connection.ForwardRemoteTcpAsync(
			new SshForwardingEndpoint(LOOPBACK, 0),
			new SshForwardingEndpoint(LOOPBACK, echo.Port),
			Token);
		Assert.NotEqual(0, forward.Binding.Port);

		ExecResult result = await _server.RunAsync(
			"cd $(mktemp -d) && head -c 262144 /dev/urandom > in"
				+ $" && nc -w 3 {LOOPBACK} {forward.Binding.Port} < in > out && cmp in out && echo same",
			Token);

		Assert.Equal("same\n", result.Stdout);
	}

	// The SOCKS proxy of our client reaches what their server reaches (RFC 1928).
	[Fact]
	public async Task OurClient_DynamicForward()
	{
		await using OurClient client = Forwarding();
		await using ISshConnection connection = await client.ConnectAsync(OpenSshServerFixture.SERVER_PORT, Token);
		await using SshSocks5Forwarding proxy = await connection.ForwardDynamicSocks5Async(cancellationToken: Token);
		using TcpClient socks = new();
		await socks.ConnectAsync(IPAddress.Loopback, proxy.Binding.Port, Token);
		NetworkStream stream = socks.GetStream();

		// No authentication, then connect to an IPv4 address (RFC 1928 sections 3 and 4).
		await stream.WriteAsync(new byte[] { 5, 1, 0 }, Token);
		byte[] method = new byte[2];
		await stream.ReadExactlyAsync(method, Token);
		Assert.Equal([5, 0], method);
		ushort port = OpenSshServerFixture.SERVER_PORT;
		await stream.WriteAsync(new byte[] { 5, 1, 0, 1, 127, 0, 0, 1, (byte)(port >> 8), (byte)port }, Token);
		byte[] reply = new byte[10];
		await stream.ReadExactlyAsync(reply, Token);
		Assert.Equal(0, reply[1]);

		Assert.StartsWith("SSH-2.0-", await ReadLineAsync(stream), StringComparison.Ordinal);
	}

	// Through their server to the same server seen from inside: two host keys are checked and two logins made.
	[Fact]
	public async Task OurClient_JumpThroughTheirServer()
	{
		await using OurClient client = Forwarding();

		await using ISshConnection connection = await client.Client.ConnectThroughAsync(
			[client.Identity(_server.HostName, _server.PublishedPort(OpenSshServerFixture.SERVER_PORT))],
			client.Identity(LOOPBACK, OpenSshServerFixture.SERVER_PORT),
			cancellationToken: Token);

		await OurClient.AssertEchoesAsync(connection, LENGTH, Token);
	}

	// Their client goes through our server to their server, with a jump host in its configuration (ssh_config, ProxyJump).
	[Fact]
	public async Task TheirClient_JumpThroughOurServer()
	{
		await using OurServer server = await StartOurServerAsync();
		OpenSshClient client = await OpenSshClient.CreateAsync(_server, server, Token);
		await _server.AuthorizeAsync(client.PublicKey, Token);
		int published = _server.PublishedPort(OpenSshServerFixture.SERVER_PORT);
		string known = string.Join(
			"\\n",
			_server.HostKeys.Select(key => $"[{LOOPBACK}]:{published} {OpenSshServerFixture.Line(key)}"));
		string configuration = $"Host jump\\n HostName {client.Machine}\\n Port {client.Port}\\nHost target\\n HostName {LOOPBACK}\\n Port {published}\\n ProxyJump jump\\n"
			+ $"Host *\\n User {OpenSshServerFixture.USER_NAME}\\n IdentityFile {client.Directory}/id\\n IdentitiesOnly yes\\n"
			+ $" UserKnownHostsFile {client.Directory}/known_hosts\\n StrictHostKeyChecking yes\\n BatchMode yes\\n";

		(string output, long exitCode, string error) = await client.RunAsync(
			$"printf '{known}\\n' >> known_hosts && printf '{configuration}' > config && timeout 90 ssh -F config target id -un",
			Token);

		OpenSshClient.AssertSucceeded(exitCode, error);
		Assert.Equal(OpenSshServerFixture.USER_NAME + "\n", output);
	}

	// A port of their client leads through our server to a service this machine reaches.
	[Fact]
	public async Task TheirClient_LocalForward()
	{
		await using LoopbackEcho echo = new();
		await using OurServer server = await StartOurServerAsync();
		OpenSshClient client = await OpenSshClient.CreateAsync(_server, server, Token);
		int port = FreePort();

		(string output, long exitCode, string error) = await client.RunAsync(
			Background(client, $"-L {LOOPBACK}:{port}:{LOOPBACK}:{echo.Port}")
				+ $" && head -c 262144 /dev/urandom > in && nc -w 3 {LOOPBACK} {port} < in > out; cmp in out && echo same; {Stop(client)}",
			Token);

		OpenSshClient.AssertSucceeded(exitCode, error);
		Assert.Equal("same\n", output);
	}

	// The SOCKS proxy of their client reaches what our server reaches.
	[Fact]
	public async Task TheirClient_DynamicForward()
	{
		await using LoopbackEcho echo = new();
		await using OurServer server = await StartOurServerAsync();
		OpenSshClient client = await OpenSshClient.CreateAsync(_server, server, Token);
		int port = FreePort();

		// The greeting, the request for the echo service and the data, all at once (RFC 1928 sections 3 and 4).
		string request = $"\\005\\001\\000\\005\\001\\000\\001\\177\\000\\000\\001\\{Convert.ToString(echo.Port >> 8, 8)}\\{Convert.ToString(echo.Port & 0xFF, 8)}through-socks";

		(string output, long exitCode, string error) = await client.RunAsync(
			Background(client, $"-D {LOOPBACK}:{port}") + $" && printf '{request}' | nc -w 3 {LOOPBACK} {port} > out; cat out; {Stop(client)}",
			Token);

		OpenSshClient.AssertSucceeded(exitCode, error);
		Assert.EndsWith("through-socks", output, StringComparison.Ordinal);
	}

	// Our server listens for their client and sends what connects there back through it, to their server (RFC 4254 section 7.1).
	[Fact]
	public async Task TheirClient_RemoteForward()
	{
		await using OurServer server = await StartOurServerAsync();
		OpenSshClient client = await OpenSshClient.CreateAsync(_server, server, Token);
		int port = FreePort();

		(_, long exitCode, string error) = await client.RunAsync(
			Background(client, $"-R {LOOPBACK}:{port}:{LOOPBACK}:{OpenSshServerFixture.SERVER_PORT}"),
			Token);
		OpenSshClient.AssertSucceeded(exitCode, error);

		try
		{
			await using OurClient through = new(_server);
			await using ISshConnection connection = await through.Client.ConnectAsync(through.Identity(LOOPBACK, port), Token);
			await OurClient.AssertEchoesAsync(connection, LENGTH, Token);
		}
		finally
		{
			_ = await client.RunAsync(Stop(client), Token);
		}
	}

	// Their ssh-add puts a key into our agent over the forwarded channel, lists it, and a login inside their session signs
	// with it (draft-ietf-sshm-ssh-agent sections 3 and 4). A client passes a request that adds a key to its agent only when
	// told to pass every request (RFC 9987 sections 7 and 10), which this case does.
	[Theory]
	[InlineData("ecdsa -b 256")]
	[InlineData("ed25519")]
	[InlineData("rsa -b 3072")]
	public async Task OurClient_AgentForwarding(string keyType)
	{
		await using ServiceProvider registry = InteropAlgorithms.BuildRegistry();
		RecordingLogger log = new();
		await using SshAgent agent = new(registry.GetRequiredService<ISshRegistry>(), new SshAgentOptions { Logger = log });
		await using ISshAgentListener listener = ListenForAgent();
		using CancellationTokenSource serving = CancellationTokenSource.CreateLinkedTokenSource(Token);
		Task served = agent.ServeAsync(listener, serving.Token);
		await using OurClient client = new(_server, static builder => builder.ConfigureForwarding(static forwarding =>
			forwarding.AddAgentForwarding(InteropAlgorithms.OWNER, static options => options.PassAllRequests = true)));
		await using ISshConnection connection = await client.ConnectAsync(OpenSshServerFixture.SERVER_PORT, Token);
		ISshChannel channel = await connection.OpenChannelAsync(SshChannelTypes.SESSION, options: null, Token);
		Assert.True(await channel.RequestAgentForwardingAsync(ConnectToAgent(listener.Address), Token));

		(byte[] output, string error, SshSessionExit exit) = await OurClient.RunOnAsync(
			channel,
			$"set -e; cd $(mktemp -d); ssh-keygen -q -t {keyType} -N '' -C forwarded -f key; ssh-add -q key; ssh-add -l | grep -c forwarded;"
				+ " ssh-add -T key.pub; cat key.pub >> /config/.ssh/authorized_keys; rm key;"
				+ " ssh -o StrictHostKeyChecking=no -o UserKnownHostsFile=/dev/null -o BatchMode=yes -o LogLevel=ERROR -p 2222 interop@127.0.0.1 id -un;"
				+ " ssh-add -D 2>&1",
			ReadOnlyMemory<byte>.Empty,
			Token);

		Assert.True(exit.ExitStatus == 0, error + log.Text);
		Assert.Equal("1\ninterop\nAll identities removed.\n", Encoding.UTF8.GetString(output));
		await serving.CancelAsync();
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => served);
	}

	// Without that setting their ssh-add lists the keys of our agent and cannot add one to it.
	[Fact]
	public async Task OurClient_AgentForwardingRefusesANewKey()
	{
		await using ServiceProvider registry = InteropAlgorithms.BuildRegistry();
		await using SshAgent agent = new(registry.GetRequiredService<ISshRegistry>(), new SshAgentOptions());
		await using ISshAgentListener listener = ListenForAgent();
		using CancellationTokenSource serving = CancellationTokenSource.CreateLinkedTokenSource(Token);
		Task served = agent.ServeAsync(listener, serving.Token);
		await using OurClient client = new(_server, static builder => builder.ConfigureForwarding(static forwarding =>
			forwarding.AddAgentForwarding(InteropAlgorithms.OWNER)));
		await using ISshConnection connection = await client.ConnectAsync(OpenSshServerFixture.SERVER_PORT, Token);
		ISshChannel channel = await connection.OpenChannelAsync(SshChannelTypes.SESSION, options: null, Token);
		Assert.True(await channel.RequestAgentForwardingAsync(ConnectToAgent(listener.Address), Token));

		// ssh-add -l ends with 1 for an agent that answers and holds nothing.
		(byte[] output, string error, SshSessionExit exit) = await OurClient.RunOnAsync(
			channel,
			"cd $(mktemp -d); ssh-keygen -q -t ed25519 -N '' -f key; ssh-add -q key 2> /dev/null && echo added; ssh-add -l > /dev/null; echo $?; rm key",
			ReadOnlyMemory<byte>.Empty,
			Token);

		Assert.True(exit.ExitStatus == 0, error);
		Assert.Equal("1\n", Encoding.UTF8.GetString(output));
		await serving.CancelAsync();
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => served);
	}

	// Their client forwards its agent; this process lists the key through our server and logs in to their server with it.
	[Fact]
	public async Task TheirClient_AgentForwarding()
	{
		await using OurServer server = await StartOurServerAsync();
		OpenSshClient client = await OpenSshClient.CreateAsync(_server, server, Token);
		(_, long made, string why) = await client.RunAsync("ssh-keygen -q -t ecdsa -N '' -C agent-key -f agent_key && cat agent_key.pub >> /config/.ssh/authorized_keys", Token);
		OpenSshClient.AssertSucceeded(made, why);

		Task<(string Output, long ExitCode, string Error)> session = client.RunAsync(
			$"eval $(ssh-agent -s) > /dev/null && ssh-add -q agent_key && {client.Ssh("-A", OurServer.AGENT)}; status=$?; ssh-agent -k > /dev/null; exit $status",
			Token);
		string? address = await server.AgentAddress.Task.WaitAsync(Token);
		Assert.NotNull(address);

		await using (SshAgentClient agent = new(ConnectToAgent(address)))
		{
			IReadOnlyList<SshAgentIdentity> identities = await agent.GetIdentitiesAsync(Token);
			SshAgentIdentity identity = Assert.Single(identities);
			await using OurClient ours = new(_server);
			await using ISshConnection connection = await ours.ConnectAsync(
				OpenSshServerFixture.SERVER_PORT,
				Token,
				new SshPublicKeyAuthenticationMethod(identity));
			await OurClient.AssertEchoesAsync(connection, 1024, Token);
		}

		server.AgentDone.TrySetResult();
		(_, long exitCode, string error) = await session;
		OpenSshClient.AssertSucceeded(exitCode, error);
	}

	public void Dispose() => _timeout.Dispose();

	// An agent listens on a Unix socket, or on a named pipe on Windows, where our server forwards to one too.
	private static ISshAgentListener ListenForAgent() => OperatingSystem.IsWindows() ? new SshNamedPipeAgentListener() : new SshUnixAgentListener();

	private static ISshAgentConnector ConnectToAgent(string address) =>
		OperatingSystem.IsWindows() ? new SshNamedPipeAgentConnector(address) : new SshUnixAgentConnector(address);

	// Their client runs in the background with its forwards, and ends when told through its control socket (ssh(1), -O).
	private static string Background(OpenSshClient client, string forwards) =>
		client.Ssh($"{forwards} -o ExitOnForwardFailure=yes -o ControlPath=control -o ControlMaster=yes -f -N", string.Empty)
			+ " > forward.log 2>&1";

	private static string Stop(OpenSshClient client) => client.Ssh("-o ControlPath=control -O exit", string.Empty) + " 2> /dev/null";

	// A port nothing listens on now, for a listener that is told its port beforehand.
	private static int FreePort()
	{
		using TcpListener listener = new(IPAddress.Loopback, 0);
		listener.Start();

		return ((IPEndPoint)listener.LocalEndpoint).Port;
	}

	private OurClient Forwarding() => new(
		_server,
		static builder => builder.ConfigureForwarding(static forwarding => forwarding.AddTcpForwarding(InteropAlgorithms.OWNER)));

	private Task<OurServer> StartOurServerAsync() => OurServer.StartAsync(
		static builder => builder.ConfigureForwarding(static forwarding => forwarding
			.AddTcpForwarding(InteropAlgorithms.OWNER)
			.AddAgentForwarding(InteropAlgorithms.OWNER)),
		Token);

	private async Task<string> ReadLineAsync(Stream stream)
	{
		StringBuilder line = new();
		byte[] one = new byte[1];

		while (line.Length < 256)
		{
			await stream.ReadExactlyAsync(one, Token);

			if (one[0] == (byte)'\n')
			{
				break;
			}

			line.Append((char)one[0]);
		}

		return line.ToString();
	}
}
