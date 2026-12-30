// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.IO.Pipes;
using System.Net.Sockets;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;

using GoldBull.Ssh.Broker.Doubles;
using GoldBull.Ssh.Client.Authentication;
using GoldBull.Ssh.Client.Connections;
using GoldBull.Ssh.Client.Sessions;

namespace GoldBull.Ssh.Broker;

[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "What is made goes into the list the test disposes.")]
public sealed partial class BrokerTests : IAsyncLifetime
{
	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly DirectoryInfo _folder = OwnFolder();
	private readonly List<IAsyncDisposable> _owned = [];
	private readonly Resolver _resolver = new();
	private readonly SshSessionClient _sessions = new();
	private readonly ManualTimeProvider _time = new();
	private readonly string _endpoint;

	public BrokerTests()
	{
		_timeout.CancelAfter(TimeSpan.FromSeconds(30));
		_endpoint = OperatingSystem.IsWindows() ? "ssh-broker-" + Guid.NewGuid().ToString("N") : Path.Combine(_folder.FullName, "run", "broker.sock");
	}

	private CancellationToken Token => _timeout.Token;

	// A test run can itself be elevated, as on a hosted Windows runner; the refusal has a test of its own.
	private SshBrokerOptions Sharing => new() { Enabled = true, Endpoint = _endpoint, AllowElevated = Environment.IsPrivilegedProcess };

	public ValueTask InitializeAsync() => ValueTask.CompletedTask;

	// Not under the temporary directory: the broker refuses a socket below a directory that others can write to.
	private static DirectoryInfo OwnFolder()
	{
		string parent = Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR") is { Length: > 0 } runtime
			? runtime
			: Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
		string folder = Path.Combine(parent, ".goldbull-broker-test-" + RandomNumberGenerator.GetHexString(8, lowercase: true));

		return OperatingSystem.IsWindows()
			? Directory.CreateDirectory(folder)
			: Directory.CreateDirectory(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
	}

	public async ValueTask DisposeAsync()
	{
		for (int index = _owned.Count - 1; index >= 0; index--)
		{
			await _owned[index].DisposeAsync();
		}

		_resolver.Dispose();
		_timeout.Dispose();
		_folder.Delete(recursive: true);
	}

	[Fact]
	[Trait("Case", "TC-BROKER-001")]
	public async Task SharingIsOffByDefault()
	{
		BrokerServer server = await StartServerAsync();
		SshBrokerOptions defaults = new() { Endpoint = _endpoint };
		await StartBrokerAsync(server, defaults);

		ISshConnection first = await ConnectAsync(server, defaults);
		ISshConnection second = await ConnectAsync(server, defaults);

		Assert.False(defaults.Enabled);
		Assert.Equal("one\n", await RunAsync(first, "echo one"));
		Assert.Equal("two\n", await RunAsync(second, "echo two"));
		Assert.Equal(2, server.Connections);
		Assert.False(EndpointExists());
	}

	[Fact]
	[Trait("Case", "TC-BROKER-002")]
	public async Task TwoClients_ShareOneConnectionAndOneAuthentication()
	{
		BrokerServer server = await StartServerAsync();
		await StartBrokerAsync(server, Sharing);

		ISshConnection first = await ConnectAsync(server, Sharing);
		ISshConnection second = await ConnectAsync(server, Sharing);

		Assert.Equal("one\n", await RunAsync(first, "echo one"));
		Assert.Equal("two\n", await RunAsync(second, "echo two"));
		Assert.Equal(1, server.Connections);
		Assert.Equal(1, server.Authentications);
		Assert.True(EndpointExists());
	}

	[Fact]
	[Trait("Case", "TC-BROKER-003")]
	public async Task LinuxEndpoint_IsOnlyTheOwners()
	{
		Assert.SkipWhen(OperatingSystem.IsWindows(), "The case is for Linux.");
		BrokerServer server = await StartServerAsync();

		await StartBrokerAsync(server, Sharing);

		if (!OperatingSystem.IsWindows())
		{
			Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(_endpoint));
			Assert.Equal(
				UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute,
				File.GetUnixFileMode(Path.GetDirectoryName(_endpoint)!));
		}
	}

	[Fact]
	[Trait("Case", "TC-BROKER-004")]
	public async Task WindowsEndpoint_GrantsTheCurrentUserOnly()
	{
		Assert.SkipUnless(OperatingSystem.IsWindows(), "The case is for Windows.");
		BrokerServer server = await StartServerAsync();
		await StartBrokerAsync(server, Sharing);

		if (OperatingSystem.IsWindows())
		{
			await using NamedPipeClientStream pipe = new(".", _endpoint, PipeDirection.InOut, PipeOptions.Asynchronous);
			await pipe.ConnectAsync(Token);
			using WindowsIdentity user = WindowsIdentity.GetCurrent();
			AuthorizationRuleCollection rules = pipe.GetAccessControl().GetAccessRules(includeExplicit: true, includeInherited: true, typeof(SecurityIdentifier));

			Assert.NotEmpty(rules);

			foreach (PipeAccessRule rule in rules)
			{
				if (rule.AccessControlType == AccessControlType.Allow)
				{
					Assert.Equal(user.User, rule.IdentityReference);
				}
			}
		}
	}

	[Fact]
	[Trait("Case", "TC-BROKER-005")]
	public async Task AnotherLocalUser_IsClosedBeforeAnyRequestAndAudited()
	{
		BrokerServer server = await StartServerAsync();
		RecordingSink audit = new();
		await StartBrokerAsync(server, Sharing, new IdentityCheck { SameUser = false }, audit);
		await using RawBrokerClient stranger = await RawBrokerClient.OpenAsync(_endpoint, Token);

		await stranger.UntilClosedAsync();

		Assert.Empty(stranger.Received);
		Assert.Equal(0, _resolver.Calls);
		SshAuditEvent refusal = Assert.Single(audit.Events);
		Assert.Equal(SshAuditEventTypes.POLICY_DECISION, refusal.Type);
		Assert.Equal(SshAuditOutcome.Denied, refusal.Outcome);
	}

	[Fact]
	[Trait("Case", "TC-BROKER-006")]
	public async Task EndpointOfAnotherUser_IsRefusedByTheClient()
	{
		Assert.SkipWhen(OperatingSystem.IsWindows(), "The test makes the endpoint as a Unix domain socket.");
		BrokerServer server = await StartServerAsync();
		MakeEndpointFolder();
		using Socket theirs = new(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
		theirs.Bind(new UnixDomainSocketEndPoint(_endpoint));
		OwnerOnly(_endpoint);
		theirs.Listen();
		SshBrokerClient client = new(Sharing, server.Client, _resolver, new IdentityCheck { OwnEndpoint = false });

		await Assert.ThrowsAsync<SshBrokerException>(async () => await client.ConnectAsync(Target(), Token));

		if (theirs.Poll(TimeSpan.FromMilliseconds(200), SelectMode.SelectRead))
		{
			using Socket accepted = await theirs.AcceptAsync(Token);
			Assert.Equal(0, await accepted.ReceiveAsync(new byte[1], Token));
		}

		Assert.Equal(0, server.Connections);
	}

	[Fact]
	[Trait("Case", "TC-BROKER-007")]
	public async Task StaleEndpoint_IsReplaced()
	{
		Assert.SkipWhen(OperatingSystem.IsWindows(), "A named pipe does not outlive its process.");
		BrokerServer server = await StartServerAsync();
		MakeEndpointFolder();

		using (Socket dead = new(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified))
		{
			// Renamed before the socket closes, so that the file stays behind as after a kill.
			dead.Bind(new UnixDomainSocketEndPoint(_endpoint + ".new"));
			File.Move(_endpoint + ".new", _endpoint);
		}

		Assert.True(EndpointExists());
		await StartBrokerAsync(server, Sharing);

		Assert.Equal("served\n", await RunAsync(await ConnectAsync(server, Sharing), "echo served"));
	}

	[Fact]
	[Trait("Case", "TC-BROKER-008")]
	public async Task NameHeldByAnotherUser_StopsTheStartAndIsLeftAlone()
	{
		Assert.SkipWhen(OperatingSystem.IsWindows(), "The test makes the name as a file.");
		BrokerServer server = await StartServerAsync();
		MakeEndpointFolder();
		await File.WriteAllTextAsync(_endpoint, "theirs", Token);
		SshBroker broker = Own(new SshBroker(Sharing, server.Client, _resolver, new IdentityCheck { OwnEndpoint = false }));

		await Assert.ThrowsAsync<SshBrokerException>(async () => await broker.StartAsync(Token));

		Assert.Equal("theirs", await File.ReadAllTextAsync(_endpoint, Token));
	}

	[Fact]
	[Trait("Case", "TC-BROKER-009")]
	public async Task SecondBroker_FailsAndTheFirstKeepsServing()
	{
		BrokerServer server = await StartServerAsync();
		await StartBrokerAsync(server, Sharing);
		SshBroker second = Own(new SshBroker(Sharing, server.Client, _resolver));

		await Assert.ThrowsAsync<SshBrokerException>(async () => await second.StartAsync(Token));

		Assert.Equal("served\n", await RunAsync(await ConnectAsync(server, Sharing), "echo served"));
	}

	[Fact]
	[Trait("Case", "TC-BROKER-010")]
	public async Task DifferentTargetsOrCredentials_GetTheirOwnConnections()
	{
		BrokerServer server = await StartServerAsync();
		await StartBrokerAsync(server, Sharing);
		SshBrokerTarget[] targets =
		[
			Target(),
			Target() with { HostName = "other.example" },
			Target() with { Port = 2222 },
			Target() with { UserName = "bob" },
			Target() with { CredentialProfile = "second" },
			Target() with { HostKeyPolicy = "strict" },
		];

		foreach (SshBrokerTarget target in targets)
		{
			Assert.Equal("ok\n", await RunAsync(await ConnectAsync(server, Sharing, target), "echo ok"));
		}

		Assert.Equal(targets.Length, server.Connections);
		Assert.Equal(targets.Length, server.Authentications);
	}

	[Fact]
	[Trait("Case", "TC-BROKER-011")]
	public async Task NoReply_HoldsACredentialOrASessionIdentifier()
	{
		BrokerServer server = await StartServerAsync();
		await StartBrokerAsync(server, Sharing);
		await using RawBrokerClient raw = await RawBrokerClient.OpenAsync(_endpoint, Token);
		uint connection = await raw.ConnectTargetAsync();

		uint channel = await raw.ExecAsync(connection, "line");
		await raw.SendAsync(RawBrokerClient.DATA, new PeerDataWriter().WriteUInt32(channel).WriteUInt32(0).WriteString("canary-input\n"));
		await raw.SendAsync(RawBrokerClient.WINDOW, new PeerDataWriter().WriteUInt32(channel).WriteUInt32(1024));
		await raw.SendAsync(RawBrokerClient.EOF, new PeerDataWriter().WriteUInt32(channel));
		await raw.ReceiveAsync(RawBrokerClient.CLOSE);
		await raw.SendAsync(RawBrokerClient.CLOSE, new PeerDataWriter().WriteUInt32(channel));
		await raw.SendAsync(99, new PeerDataWriter().WriteUInt32(channel));
		await raw.UntilClosedAsync();

		ReadOnlyMemory<byte> sessionId = (await server.ProgramAsync(0, Token)).SessionId;
		ReadOnlySpan<byte> replies = raw.Received.ToArray();
		Assert.True(replies.IndexOf("got:canary-input"u8) >= 0);
		Assert.True(replies.IndexOf(Encoding.UTF8.GetBytes(BrokerServer.PASSWORD)) < 0);
		Assert.True(replies.IndexOf(_resolver.PrivateScalar) < 0);
		Assert.True(replies.IndexOf(sessionId.Span) < 0);
	}

	[Theory]
	[InlineData(RawBrokerClient.DATA)]
	[InlineData(RawBrokerClient.WINDOW)]
	[InlineData(RawBrokerClient.REQUEST)]
	[InlineData(RawBrokerClient.CLOSE)]
	[Trait("Case", "TC-BROKER-012")]
	public async Task ChannelOfAnotherClient_IsRefusedAndTheAskerIsClosed(byte type)
	{
		BrokerServer server = await StartServerAsync();
		await StartBrokerAsync(server, Sharing);
		await using RawBrokerClient victim = await RawBrokerClient.OpenAsync(_endpoint, Token);
		uint theirs = await victim.ExecAsync(await victim.ConnectTargetAsync(), "line");
		await using RawBrokerClient intruder = await RawBrokerClient.OpenAsync(_endpoint, Token);
		await intruder.ExecAsync(await intruder.ConnectTargetAsync(), "wait");
		PeerDataWriter fields = new PeerDataWriter().WriteUInt32(theirs);
		_ = type switch
		{
			RawBrokerClient.DATA => fields.WriteUInt32(0).WriteString("intruder\n"),
			RawBrokerClient.WINDOW => fields.WriteUInt32(1024),
			RawBrokerClient.REQUEST => fields.WriteString("signal").WriteBoolean(false).WriteString(new PeerDataWriter().WriteString("KILL").ToArray()),
			_ => fields,
		};

		await intruder.SendAsync(type, fields);
		await intruder.UntilClosedAsync();

		ServerProgram program = await server.ProgramAsync(0, Token);
		Assert.False(program.Disposed.IsCompleted);
		await victim.SendAsync(RawBrokerClient.DATA, new PeerDataWriter().WriteUInt32(theirs).WriteUInt32(0).WriteString("mine\n"));
		await victim.ReceiveAsync(RawBrokerClient.CLOSE);
		Assert.Equal("mine", Assert.Single(program.Read));
	}

	[Fact]
	[Trait("Case", "TC-BROKER-013")]
	public async Task ClientThatDies_LosesOnlyItsChannels()
	{
		BrokerServer server = await StartServerAsync();
		await StartBrokerAsync(server, Sharing);
		await using RawBrokerClient first = await RawBrokerClient.OpenAsync(_endpoint, Token);
		await first.ExecAsync(await first.ConnectTargetAsync(), "wait");
		ServerProgram dying = await server.ProgramAsync(0, Token);
		await using RawBrokerClient second = await RawBrokerClient.OpenAsync(_endpoint, Token);
		uint kept = await second.ExecAsync(await second.ConnectTargetAsync(), "line");

		await first.DisposeAsync();

		await dying.Disposed.WaitAsync(Token);
		ServerProgram living = await server.ProgramAsync(1, Token);
		await second.SendAsync(RawBrokerClient.DATA, new PeerDataWriter().WriteUInt32(kept).WriteUInt32(0).WriteString("still\n"));
		await second.ReceiveAsync(RawBrokerClient.CLOSE);
		Assert.Equal("still", Assert.Single(living.Read));
		Assert.Equal(1, server.Connections);
	}

	[Fact]
	[Trait("Case", "TC-BROKER-014")]
	public async Task BrokerThatDies_FailsTheCallWithoutSendingTheCommandAgain()
	{
		BrokerServer server = await StartServerAsync();
		SshBroker broker = await StartBrokerAsync(server, Sharing);
		ISshConnection connection = await ConnectAsync(server, Sharing);
		ISshChannel channel = await connection.OpenChannelAsync("session", cancellationToken: Token);
		await using ISshRemoteProgram command = await _sessions.StartCommandAsync(channel, "wait", cancellationToken: Token);
		await server.ProgramAsync(0, Token);

		await broker.DisposeAsync();

		SshDisconnectedException lost = await Assert.ThrowsAsync<SshDisconnectedException>(() => command.Completion.WaitAsync(Token));
		Assert.Equal(SshDisconnectReason.ConnectionLost, lost.Disconnect?.Reason);
		Assert.Single(server.Programs);
	}

	[Fact]
	[Trait("Case", "TC-BROKER-015")]
	public async Task MessageOfTheLargestLength_IsProcessed()
	{
		BrokerServer server = await StartServerAsync();
		await StartBrokerAsync(server, Sharing);
		await using RawBrokerClient raw = await RawBrokerClient.OpenAsync(_endpoint, Token);
		uint channel = await raw.ExecAsync(await raw.ConnectTargetAsync(), "line");

		// A request: data is held to the window of its channel, which is smaller than the largest message.
		string value = new('x', RawBrokerClient.MAXIMUM_LENGTH - 18);
		byte[] frame = RawBrokerClient.Frame(
			RawBrokerClient.REQUEST,
			new PeerDataWriter().WriteUInt32(channel).WriteString("env").WriteBoolean(true).WriteString(value).ToArray());
		await raw.SendRawAsync(frame);
		PeerDataReader reply = (await raw.ReceiveAsync(RawBrokerClient.REPLY)).Reader;

		// It was read and answered: too large for a server, so it failed, and the client goes on.
		Assert.Equal(RawBrokerClient.MAXIMUM_LENGTH + 4, frame.Length);
		Assert.Equal(channel, reply.ReadUInt32());
		Assert.False(reply.ReadBoolean());
		await raw.SendAsync(RawBrokerClient.DATA, new PeerDataWriter().WriteUInt32(channel).WriteUInt32(0).WriteString("after\n"));
		await raw.ReceiveAsync(RawBrokerClient.CLOSE);
		Assert.Equal("after", Assert.Single((await server.ProgramAsync(0, Token)).Read));
	}

	[Theory]
	[InlineData("version")]
	[InlineData("length")]
	[InlineData("truncated")]
	[Trait("Case", "TC-BROKER-015")]
	public async Task BadMessage_ClosesThatClientOnly(string fault)
	{
		BrokerServer server = await StartServerAsync();
		await StartBrokerAsync(server, Sharing);
		await using RawBrokerClient good = await RawBrokerClient.OpenAsync(_endpoint, Token);
		uint connection = await good.ConnectTargetAsync();
		await using RawBrokerClient bad = await RawBrokerClient.OpenAsync(_endpoint, Token);
		byte[] fields = new PeerDataWriter().WriteUInt32(1).ToArray();

		await bad.SendRawAsync(fault switch
		{
			"version" => RawBrokerClient.Frame(RawBrokerClient.CLOSE, fields, version: 2),
			"length" => RawBrokerClient.Frame(RawBrokerClient.DATA, fields, length: RawBrokerClient.MAXIMUM_LENGTH + 1),
			_ => RawBrokerClient.Frame(RawBrokerClient.DATA, fields, length: 100),
		});

		if (fault == "truncated")
		{
			bad.ShutdownWrites();
		}

		await bad.UntilClosedAsync();
		await good.ExecAsync(connection, "echo good");
	}

	[Fact]
	[Trait("Case", "TC-BROKER-016")]
	public async Task ClientThatStopsReading_DoesNotHoldUpTheOthers()
	{
		BrokerServer server = await StartServerAsync();
		await StartBrokerAsync(server, Sharing);
		await using RawBrokerClient stopped = await RawBrokerClient.OpenAsync(_endpoint, Token);
		await stopped.ExecAsync(await stopped.ConnectTargetAsync(), "flood", window: 1u << 30);
		long before = GC.GetTotalMemory(forceFullCollection: true);
		ISshConnection other = await ConnectAsync(server, Sharing);
		ISshChannel channel = await other.OpenChannelAsync("session", cancellationToken: Token);
		await using ISshRemoteProgram command = await _sessions.StartCommandAsync(channel, "sink", cancellationToken: Token);

		await channel.Stream.WriteAsync(new byte[4 * 1024 * 1024], Token);
		await channel.CompleteWritesAsync(Token);
		using StreamReader output = new(channel.Stream);

		Assert.Equal("done\n", await output.ReadToEndAsync(Token));
		Assert.Equal(1, server.Connections);
		Assert.InRange(GC.GetTotalMemory(forceFullCollection: true) - before, long.MinValue, 32 * 1024 * 1024);

		// A write that makes no progress closes the client.
		await Task.Delay(200, Token);
		_time.Advance(TimeSpan.FromSeconds(30));
		await stopped.UntilClosedAsync();
	}

	[Fact]
	[Trait("Case", "TC-BROKER-017")]
	public async Task IdleConnection_EndsAfterTheIdleTime()
	{
		BrokerServer server = await StartServerAsync();
		await StartBrokerAsync(server, Sharing);
		ISshConnection connection = await ConnectAsync(server, Sharing);
		Assert.Equal("ok\n", await RunAsync(connection, "echo ok"));
		await connection.DisposeAsync();
		await Task.Delay(200, Token);

		_time.Advance(TimeSpan.FromMinutes(10) - TimeSpan.FromMilliseconds(1));
		await Task.Delay(200, Token);
		Assert.Equal(1, server.Connections);
		_time.Advance(TimeSpan.FromMilliseconds(1));

		while (server.Connections > 0)
		{
			await Task.Delay(10, Token);
		}
	}

	[Fact]
	[Trait("Case", "TC-BROKER-018")]
	public async Task ChannelTheServerOpens_IsRefused()
	{
		BrokerServer server = await StartServerAsync();
		await StartBrokerAsync(server, Sharing);
		ISshConnection connection = await ConnectAsync(server, Sharing);

		Assert.Equal("refused\n", await RunAsync(connection, "open"));
	}

	[Fact]
	[Trait("Case", "TC-BROKER-008")]
	public async Task PipeNameThatIsTaken_StopsTheStartAndIsLeftAlone()
	{
		Assert.SkipUnless(OperatingSystem.IsWindows(), "The test makes the name as a named pipe.");
		BrokerServer server = await StartServerAsync();
		await using NamedPipeServerStream theirs = new(_endpoint, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
		SshBroker broker = Own(new SshBroker(Sharing, server.Client, _resolver));

		await Assert.ThrowsAsync<SshBrokerException>(async () => await broker.StartAsync(Token));

		Task waiting = theirs.WaitForConnectionAsync(Token);
		await using NamedPipeClientStream client = new(".", _endpoint, PipeDirection.InOut, PipeOptions.Asynchronous);
		await client.ConnectAsync(Token);
		await waiting;
	}

	// A pipe of another computer would be reached over the network.
	[Theory]
	[InlineData(@"\\server\pipe\broker")]
	[InlineData(@"\\.\pipe\")]
	[InlineData(@"folder\broker")]
	[InlineData("folder/broker")]
	[Trait("Case", "TC-BROKER-004")]
	public async Task PipeNameThatIsNotLocal_IsRefused(string endpoint)
	{
		Assert.SkipUnless(OperatingSystem.IsWindows(), "Named pipes are a Windows feature.");
		BrokerServer server = await StartServerAsync();
		SshBrokerOptions options = new() { Enabled = true, Endpoint = endpoint, AllowElevated = Environment.IsPrivilegedProcess };
		SshBroker broker = Own(new SshBroker(options, server.Client, _resolver));

		await Assert.ThrowsAsync<SshBrokerException>(async () => await broker.StartAsync(Token));
	}

	[Fact]
	[Trait("Case", "TC-BROKER-019")]
	public async Task TargetThatForwards_GetsAConnectionOfItsOwn()
	{
		BrokerServer server = await StartServerAsync();
		await StartBrokerAsync(server, Sharing);
		ISshConnection shared = await ConnectAsync(server, Sharing);
		Assert.Equal("one\n", await RunAsync(shared, "echo one"));

		ISshConnection forwarding = await ConnectAsync(server, Sharing, Target() with { Forwarding = true });

		Assert.Equal("two\n", await RunAsync(forwarding, "echo two"));
		Assert.Equal(2, server.Connections);
	}

	private static SshBrokerTarget Target() => new() { HostName = "server.example", UserName = "alice" };

	// The pipes are listed and not asked for by path, which would open an instance of the pipe.
	private bool EndpointExists() => OperatingSystem.IsWindows() ? Directory.EnumerateFiles(@"\\.\pipe\", _endpoint).Any() : File.Exists(_endpoint);

	private T Own<T>(T owned)
		where T : IAsyncDisposable
	{
		_owned.Add(owned);

		return owned;
	}

	private async Task<BrokerServer> StartServerAsync()
	{
		BrokerServer server = Own(await BrokerServer.StartAsync(Token));
		_resolver.Trust = server.HostTrust;

		return server;
	}

	private void MakeEndpointFolder()
	{
		if (!OperatingSystem.IsWindows())
		{
			Directory.CreateDirectory(Path.GetDirectoryName(_endpoint)!, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
		}
	}

	private static void OwnerOnly(string file)
	{
		if (!OperatingSystem.IsWindows())
		{
			File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite);
		}
	}

	private async Task<SshBroker> StartBrokerAsync(BrokerServer server, SshBrokerOptions options, ISshBrokerIdentityCheck? identityCheck = null, ISshAuditSink? audit = null)
	{
		SshBroker broker = Own(new SshBroker(options, server.Client, _resolver, identityCheck, audit, _time));
		await broker.StartAsync(Token);

		return broker;
	}

	private async Task<ISshConnection> ConnectAsync(BrokerServer server, SshBrokerOptions options, SshBrokerTarget? target = null)
	{
		SshBrokerClient client = new(options, server.Client, _resolver);

		return Own(await client.ConnectAsync(target ?? Target(), Token));
	}

	private async Task<string> RunAsync(ISshConnection connection, string command)
	{
		ISshChannel channel = await connection.OpenChannelAsync("session", cancellationToken: Token);
		await using ISshRemoteProgram program = await _sessions.StartCommandAsync(channel, command, cancellationToken: Token);
		using StreamReader output = new(channel.Stream);
		string text = await output.ReadToEndAsync(Token);
		Assert.Equal(0u, (await program.Completion.WaitAsync(Token)).ExitStatus);

		return text;
	}

	private sealed class Resolver : ISshBrokerTargetResolver, ISshPasswordProvider, IDisposable
	{
		private readonly List<ECDsa> _keys = [ECDsa.Create(ECCurve.NamedCurves.nistP256)];
		private int _calls;

		public int Calls => Volatile.Read(ref _calls);

		/// <summary>Gets or sets the trust in the server's host key that each identity carries.</summary>
		public SshHostTrust? Trust { get; set; }

		/// <summary>Gets or sets what changes an identity before it is returned.</summary>
		public Func<SshBrokerTarget, SshConnectionIdentity, ValueTask<SshConnectionIdentity?>>? Change { get; set; }

		public byte[] PrivateScalar => _keys[^1].ExportParameters(includePrivateParameters: true).D!;

		/// <summary>Gets or sets which password the profile holds by now.</summary>
		public int PasswordVersion { get; set; }

		/// <summary>Gets or sets what is waited for before the password is given.</summary>
		public Func<Task>? BeforePassword { get; set; }

		/// <summary>Gives the profile another key.</summary>
		public void RotateKey() => _keys.Add(ECDsa.Create(ECCurve.NamedCurves.nistP256));

		[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The resolver owns the key the signer uses.")]
		public ValueTask<SshConnectionIdentity?> ResolveAsync(SshBrokerTarget target, CancellationToken cancellationToken = default)
		{
			Interlocked.Increment(ref _calls);
			SshConnectionIdentity identity = new()
			{
				HostName = target.HostName,
				Port = target.Port,
				UserName = target.UserName,
				Credentials = new SshCredentialSet
				{
					Methods = [new SshPublicKeyAuthenticationMethod(new SshEcdsaPrivateKey(_keys[^1])), new VersionedPassword(this, PasswordVersion)],
				},
				HostTrust = Trust,
			};

			return Change is null ? ValueTask.FromResult<SshConnectionIdentity?>(identity) : Change(target, identity);
		}

		public async ValueTask<char[]?> GetPasswordAsync(SshPasswordRequest request, CancellationToken cancellationToken = default)
		{
			if (BeforePassword is not null)
			{
				await BeforePassword().WaitAsync(cancellationToken);
			}

			return BrokerServer.PASSWORD.ToCharArray();
		}

		public ValueTask<char[]?> GetNewPasswordAsync(SshPasswordRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<char[]?>(null);

		public void Dispose() => _keys.ForEach(static key => key.Dispose());
	}

	// A password whose holder numbers it, so that the broker can tell one from the next without seeing it.
	private sealed class VersionedPassword(ISshPasswordProvider provider, int version) : ISshComparableAuthenticationMethod
	{
		private readonly SshPasswordAuthenticationMethod _password = new(provider);

		public string Name => _password.Name;

		public SshTransportProtections RequiredProtection => _password.RequiredProtection;

		public IReadOnlyList<SshMessageDeclaration> Messages => _password.Messages;

		public ReadOnlyMemory<byte> CredentialIdentity { get; } = BitConverter.GetBytes(version);

		public ValueTask AuthenticateAsync(ISshClientAuthenticationContext context, CancellationToken cancellationToken = default) =>
			_password.AuthenticateAsync(context, cancellationToken);
	}

	private sealed class IdentityCheck : ISshBrokerIdentityCheck
	{
		public bool SameUser { get; init; } = true;

		public bool OwnEndpoint { get; init; } = true;

		public bool OwnBroker { get; init; } = true;

		public bool Fails { get; init; }

		public ValueTask<SshBrokerPeer> CheckClientAsync(Stream connection, CancellationToken cancellationToken = default) =>
			Fails ? throw new IOException("The peer cannot be named.") : ValueTask.FromResult(new SshBrokerPeer { IsCurrentUser = SameUser, ProcessId = 4711 });

		public ValueTask<bool> CheckBrokerAsync(Stream connection, CancellationToken cancellationToken = default) => ValueTask.FromResult(OwnBroker);

		public ValueTask<bool> IsOwnEndpointAsync(string endpoint, CancellationToken cancellationToken = default) => ValueTask.FromResult(OwnEndpoint);
	}

	private sealed class RecordingSink : ISshAuditSink
	{
		public ConcurrentQueue<SshAuditEvent> Events { get; } = new();

		/// <summary>Gets the type of event the sink does not take.</summary>
		public string? Refused { get; init; }

		/// <summary>Gets the type of event the sink does not take until <see cref="Release"/> completes.</summary>
		public string? Held { get; init; }

		public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

		/// <summary>Gets what completes when the sink holds an event.</summary>
		public TaskCompletionSource Holding { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public async ValueTask WriteAsync(SshAuditEvent auditEvent, SshAuditChainLink? chain = null, CancellationToken cancellationToken = default)
		{
			if (auditEvent.Type == Held)
			{
				Holding.TrySetResult();
				await Release.Task.WaitAsync(cancellationToken);
			}

			if (auditEvent.Type == Refused)
			{
				throw new IOException("The sink takes no event of the type.");
			}

			Events.Enqueue(auditEvent);
		}
	}
}
