// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Sockets;
using System.Text;

using GoldBull.Ssh.Broker.Doubles;
using GoldBull.Ssh.Client.Authentication;
using GoldBull.Ssh.Client.Connections;
using GoldBull.Ssh.Client.Features;
using GoldBull.Ssh.Client.Sessions;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Broker;

// The ways around the controls of the broker design page. Each test belongs to the case whose control it tries to pass.
public sealed partial class BrokerTests
{
	// TC-BROKER-024: a flag that does not keep the lock file from being opened through a link stops the start.
	[Fact]
	[Trait("Case", "TC-BROKER-024")]
	public void FlagThatFollowsALink_IsRefused()
	{
		Assert.SkipUnless(OperatingSystem.IsLinux(), "The flag is that of Linux.");

		if (!OperatingSystem.IsLinux())
		{
			return;
		}

		SshBrokerNative.DemandNoFollow(SshBrokerNative.NoFollow);

#pragma warning disable CA1416 // Skipped off Linux above; the analyzer does not carry that into the lambda.
		Assert.Throws<SshBrokerException>(static () => SshBrokerNative.DemandNoFollow(0));
#pragma warning restore CA1416
	}

	// TC-BROKER-001: sharing starts only when asked for, and in an elevated process only when that is asked for too.
	[Fact]
	[Trait("Case", "TC-BROKER-001")]
	public async Task ElevatedStart_IsRefusedUnlessSet()
	{
		BrokerServer server = await StartServerAsync();
		SshBrokerOptions unset = Sharing;
		unset.AllowElevated = false;
		SshBroker refused = Own(new SshBroker(unset, server.Client, _resolver));
		refused.IsElevated = static () => true;

		await Assert.ThrowsAsync<SshBrokerException>(async () => await refused.StartAsync(Token));
		Assert.False(EndpointExists());

		SshBrokerOptions allowed = Sharing;
		allowed.AllowElevated = true;
		SshBroker started = Own(new SshBroker(allowed, server.Client, _resolver));
		started.IsElevated = static () => true;
		await started.StartAsync(Token);

		Assert.True(EndpointExists());
	}

	[Fact]
	[Trait("Case", "TC-BROKER-001")]
	public async Task NoBroker_FailsTheClientWithoutConnectingOnItsOwn()
	{
		BrokerServer server = await StartServerAsync();
		MakeEndpointFolder();

		await Assert.ThrowsAsync<SshBrokerException>(async () => await ConnectAsync(server, Sharing));

		Assert.Equal(0, server.Connections);
		Assert.Equal(0, _resolver.Calls);
	}

	[Theory]
	[InlineData("folder-mode")]
	[InlineData("ancestor-mode")]
	[InlineData("linked-folder")]
	[InlineData("linked-lock")]
	[InlineData("linked-socket")]
	[InlineData("relative")]
	[InlineData("dot-part")]
	[InlineData("too-long")]
	[Trait("Case", "TC-BROKER-003")]
	public async Task UnsafeEndpoint_StopsTheStart(string fault)
	{
		Assert.SkipWhen(OperatingSystem.IsWindows(), "The rules are those of a Unix domain socket.");

		if (OperatingSystem.IsWindows())
		{
			return;
		}

		const UnixFileMode OWNER = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
		BrokerServer server = await StartServerAsync();
		SshBrokerOptions options = Sharing;
		string folder = Path.GetDirectoryName(_endpoint)!;
		string other = Path.Combine(_folder.FullName, "other");
		Directory.CreateDirectory(other, OWNER);

		switch (fault)
		{
			case "folder-mode":
				MakeEndpointFolder();
				File.SetUnixFileMode(folder, OWNER | UnixFileMode.GroupRead | UnixFileMode.GroupExecute);
				break;
			case "ancestor-mode":
				File.SetUnixFileMode(other, OWNER | UnixFileMode.GroupWrite | UnixFileMode.GroupExecute);
				options.Endpoint = Path.Combine(other, "run", "broker.sock");
				break;
			case "linked-folder":
				Directory.CreateSymbolicLink(folder, other);
				break;
			case "linked-lock":
				MakeEndpointFolder();
				File.CreateSymbolicLink(_endpoint + ".lock", Path.Combine(other, "lock"));
				break;
			case "linked-socket":
				MakeEndpointFolder();
				File.CreateSymbolicLink(_endpoint, Path.Combine(other, "broker.sock"));
				break;
			case "relative":
				options.Endpoint = Path.Combine("run", "broker.sock");
				break;
			case "dot-part":
				options.Endpoint = Path.Combine(_folder.FullName, ".", "run", "broker.sock");
				break;
			default:
				options.Endpoint = Path.Combine(folder, new string('s', 120));
				break;
		}

		SshBroker broker = Own(new SshBroker(options, server.Client, _resolver));

		await Assert.ThrowsAsync<SshBrokerException>(async () => await broker.StartAsync(Token));
		Assert.False(File.Exists(Path.Combine(other, "broker.sock")));
		Assert.False(File.Exists(Path.Combine(other, "lock")));
	}

	[Fact]
	[Trait("Case", "TC-BROKER-003")]
	public async Task LinkHigherUp_IsFollowedAndItsFoldersChecked()
	{
		Assert.SkipWhen(OperatingSystem.IsWindows(), "The rules are those of a Unix domain socket.");

		if (OperatingSystem.IsWindows())
		{
			return;
		}

		const UnixFileMode OWNER = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
		BrokerServer server = await StartServerAsync();
		string real = Path.Combine(_folder.FullName, "real");
		string link = Path.Combine(_folder.FullName, "link");
		Directory.CreateDirectory(real, OWNER);
		Directory.CreateSymbolicLink(link, real);
		SshBrokerOptions options = Sharing;
		options.Endpoint = Path.Combine(link, "run", "broker.sock");

		SshBroker broker = await StartBrokerAsync(server, options);
		Assert.Equal("linked\n", await RunAsync(await ConnectAsync(server, options), "echo linked"));
		await broker.DisposeAsync();

		File.SetUnixFileMode(real, OWNER | UnixFileMode.OtherWrite | UnixFileMode.OtherExecute);
		SshBroker again = Own(new SshBroker(options, server.Client, _resolver));
		await Assert.ThrowsAsync<SshBrokerException>(async () => await again.StartAsync(Token));
	}

	[Theory]
	[InlineData("folder")]
	[InlineData("socket")]
	[Trait("Case", "TC-BROKER-006")]
	public async Task ClientRefusesAnEndpointThatOthersCanReach(string fault)
	{
		Assert.SkipWhen(OperatingSystem.IsWindows(), "The rules are those of a Unix domain socket.");

		if (OperatingSystem.IsWindows())
		{
			return;
		}

		BrokerServer server = await StartServerAsync();
		await StartBrokerAsync(server, Sharing);
		string changed = fault == "folder" ? Path.GetDirectoryName(_endpoint)! : _endpoint;
		File.SetUnixFileMode(changed, File.GetUnixFileMode(changed) | UnixFileMode.GroupRead | UnixFileMode.GroupWrite);

		await Assert.ThrowsAsync<SshBrokerException>(async () => await ConnectAsync(server, Sharing));

		Assert.Equal(0, _resolver.Calls);
	}

	[Fact]
	[Trait("Case", "TC-BROKER-005")]
	public async Task PeerCheckThatFails_ClosesTheClientAndIsAudited()
	{
		BrokerServer server = await StartServerAsync();
		RecordingSink audit = new();
		await StartBrokerAsync(server, Sharing, new IdentityCheck { Fails = true }, audit);
		await using RawBrokerClient stranger = await RawBrokerClient.OpenAsync(_endpoint, Token);

		await stranger.UntilClosedAsync();

		Assert.Empty(stranger.Received);
		Assert.Equal(SshAuditOutcome.Denied, Assert.Single(audit.Events).Outcome);
	}

	// The check of the connected end, which holds when the name was taken between the check of the files and the connect.
	[Fact]
	[Trait("Case", "TC-BROKER-006")]
	public async Task BrokerOfAnotherUser_IsSentNothing()
	{
		BrokerServer server = await StartServerAsync();
		await StartBrokerAsync(server, Sharing);
		SshBrokerClient client = new(Sharing, server.Client, _resolver, new IdentityCheck { OwnBroker = false });

		await Assert.ThrowsAsync<SshBrokerException>(async () => await client.ConnectAsync(Target(), Token));

		Assert.Equal(0, _resolver.Calls);
		Assert.Equal(0, server.Connections);
	}

	[Theory]
	[InlineData("none")]
	[InlineData("no-credentials")]
	[InlineData("no-trust")]
	[InlineData("unknown-keys")]
	[Trait("Case", "TC-BROKER-010")]
	public async Task IdentityWithoutItsOwnTerms_IsRefused(string fault)
	{
		BrokerServer server = await StartServerAsync();
		await StartBrokerAsync(server, Sharing);
		_resolver.Change = (_, identity) => ValueTask.FromResult(fault switch
		{
			"none" => null,
			"no-credentials" => identity with { Credentials = null },
			"no-trust" => identity with { HostTrust = null },
			_ => identity with { HostTrust = new SshHostTrust { Verifier = server, UnknownKeys = new AcceptAll() } },
		});
		await using RawBrokerClient raw = await RawBrokerClient.OpenAsync(_endpoint, Token);

		await raw.SendAsync(RawBrokerClient.CONNECT, RawBrokerClient.Target());

		Assert.Equal(1u, await FailureAsync(raw));
		Assert.Equal(0, server.Connections);
		Assert.Equal(0, server.Authentications);
	}

	[Theory]
	[InlineData(256, 22u, 5, 0)]
	[InlineData(14, 0u, 5, 0)]
	[InlineData(14, 65536u, 5, 0)]
	[InlineData(14, 22u, 256, 0)]
	[InlineData(14, 22u, 5, 257)]
	[InlineData(0, 22u, 5, 0)]
	[Trait("Case", "TC-BROKER-010")]
	public async Task TargetOutOfRange_IsRefusedUnresolved(int host, uint port, int user, int profile)
	{
		BrokerServer server = await StartServerAsync();
		await StartBrokerAsync(server, Sharing);
		await using RawBrokerClient raw = await RawBrokerClient.OpenAsync(_endpoint, Token);

		await raw.SendAsync(RawBrokerClient.CONNECT, RawBrokerClient.Target(host: new string('h', host), port: port, user: new string('u', user), profile: new string('p', profile)));

		Assert.Equal(7u, await FailureAsync(raw));
		Assert.Equal(0, _resolver.Calls);
	}

	[Fact]
	[Trait("Case", "TC-BROKER-010")]
	public async Task TargetTheResolverNowRefuses_IsNotServedFromTheOpenConnection()
	{
		BrokerServer server = await StartServerAsync();
		await StartBrokerAsync(server, Sharing);
		Assert.Equal("one\n", await RunAsync(await ConnectAsync(server, Sharing), "echo one"));
		_resolver.Change = static (_, _) => ValueTask.FromResult<SshConnectionIdentity?>(null);

		await Assert.ThrowsAsync<SshBrokerException>(async () => await ConnectAsync(server, Sharing));

		Assert.Equal(1, server.Connections);
	}

	// The server closes the channel while a request of the client is still with the broker, here held by the audit. The
	// CLOSE comes after the reply, as a server sends it: ahead of it, the request would fail for a closed channel, which a
	// server that answers and closes at once brings about by itself.
	[Fact]
	[Trait("Case", "TC-BROKER-002")]
	public async Task ServerClose_FollowsTheReplyToAnEarlierRequest()
	{
		BrokerServer server = await StartServerAsync();
		RecordingSink sink = new() { Held = SshAuditEventTypes.SUBSYSTEM };
		await StartBrokerAsync(server, Sharing, audit: sink);
		ISshConnection connection = await ConnectAsync(server, Sharing);
		ISshChannel channel = await connection.OpenChannelAsync("session", cancellationToken: Token);
		await using ISshRemoteProgram program = await _sessions.StartCommandAsync(channel, "wait", cancellationToken: Token);
		Task<bool> asked = channel.SendRequestAsync(SshSessionRequests.Subsystem("sftp"), Token).AsTask();

		// The command is ended, by disposing it, only when the broker holds the request: the request is then the earlier one.
		await sink.Holding.Task.WaitAsync(Token);
		await (await server.ProgramAsync(0, Token)).DisposeAsync();
		using StreamReader output = new(channel.Stream);
		Assert.Empty(await output.ReadToEndAsync(Token));

		// No CLOSE may arrive while the request is held. That nothing arrives can only be watched for a while; a pass does not
		// depend on how long.
		Assert.NotSame(asked, await Task.WhenAny(asked, Task.Delay(TimeSpan.FromMilliseconds(500), Token)));
		sink.Release.SetResult();

		Assert.False(await asked);
		await channel.Closed.WaitAsync(Token);
	}

	[Theory]
	[InlineData(SshAuditEventTypes.CONNECTION)]
	[InlineData(SshAuditEventTypes.COMMAND)]
	[Trait("Case", "TC-BROKER-011")]
	public async Task RequestTheAuditDoesNotTake_IsRefused(string type)
	{
		BrokerServer server = await StartServerAsync();
		await StartBrokerAsync(server, Sharing, audit: new RecordingSink { Refused = type });

		if (type == SshAuditEventTypes.CONNECTION)
		{
			await Assert.ThrowsAsync<SshBrokerException>(async () => await ConnectAsync(server, Sharing));
		}
		else
		{
			ISshConnection connection = await ConnectAsync(server, Sharing);
			ISshChannel channel = await connection.OpenChannelAsync("session", cancellationToken: Token);
			await Assert.ThrowsAsync<SshException>(async () => await _sessions.StartCommandAsync(channel, "echo no", cancellationToken: Token));
		}

		Assert.Empty(server.Programs);
	}

	[Fact]
	[Trait("Case", "TC-BROKER-011")]
	public async Task Audit_NamesWhatWasAskedAndTheProcess()
	{
		BrokerServer server = await StartServerAsync();
		RecordingSink audit = new();
		await StartBrokerAsync(server, Sharing, new IdentityCheck(), audit);
		ISshConnection connection = await ConnectAsync(server, Sharing);

		Assert.Equal("audited\n", await RunAsync(connection, "echo audited"));
		ISshChannel tunnel = await connection.OpenChannelAsync(
			"direct-tcpip",
			new SshChannelOptions { Data = new PeerDataWriter().WriteString("db.internal").WriteUInt32(5432).WriteString("127.0.0.1").WriteUInt32(1).ToArray() },
			Token);
		using StreamReader reached = new(tunnel.Stream);
		Assert.Equal("db.internal:5432", await reached.ReadToEndAsync(Token));

		SshAuditEvent[] events = [.. audit.Events];
		Assert.All(events, static entry => Assert.Equal("4711", entry.Properties["processId"]));
		Assert.Contains(events, static entry => entry.Type == SshAuditEventTypes.CONNECTION && entry.Outcome == SshAuditOutcome.Success && entry.Target == "server.example:22" && entry.UserName == "alice");
		Assert.Contains(events, static entry => entry.Type == SshAuditEventTypes.COMMAND && entry.Target == "echo audited");
		Assert.Contains(events, static entry => entry.Type == SshAuditEventTypes.FORWARDING && entry.Target == "db.internal:5432");
		Assert.DoesNotContain(events, static entry => entry.ToString().Contains(BrokerServer.PASSWORD, StringComparison.Ordinal));
	}

	[Fact]
	[Trait("Case", "TC-BROKER-011")]
	public async Task RequestOutsideTheList_NeverReachesTheServer()
	{
		BrokerServer server = await StartServerAsync();
		await StartBrokerAsync(server, Sharing);
		await using RawBrokerClient raw = await RawBrokerClient.OpenAsync(_endpoint, Token);
		uint channel = await raw.ExecAsync(await raw.ConnectTargetAsync(), "wait");

		await raw.SendAsync(
			RawBrokerClient.REQUEST,
			new PeerDataWriter().WriteUInt32(channel).WriteString("probe@goldbull.test").WriteBoolean(true).WriteString(string.Empty));
		PeerDataReader reply = (await raw.ReceiveAsync(RawBrokerClient.REPLY)).Reader;

		Assert.Equal(channel, reply.ReadUInt32());
		Assert.False(reply.ReadBoolean());
		Assert.Equal(0, server.Probes);

		// The server does answer it on a connection of its own.
		ISshConnection direct = Own(await server.Client.ConnectAsync((await _resolver.ResolveAsync(Target(), Token))!, Token));
		ISshChannel session = await direct.OpenChannelAsync("session", cancellationToken: Token);
		Assert.True(await session.SendRequestAsync(new SshRequest("probe@goldbull.test", default, WantReply: true), Token));
		Assert.Equal(1, server.Probes);
	}

	[Fact]
	[Trait("Case", "TC-BROKER-011")]
	public async Task SharedConnection_GivesNothingOfItsOwnSession()
	{
		BrokerServer server = await StartServerAsync();
		await StartBrokerAsync(server, Sharing);

		ISshConnection connection = await ConnectAsync(server, Sharing);

		Assert.True(connection.SessionId.IsEmpty);
		Assert.Empty(connection.PeerExtensions);
		Assert.NotEmpty(connection.Algorithms.KeyExchange);
		await Assert.ThrowsAsync<NotSupportedException>(async () => await connection.SendGlobalRequestAsync(new SshRequest("x@goldbull.test", default, WantReply: true), Token));
		await Assert.ThrowsAsync<NotSupportedException>(async () => await connection.RequestKeyExchangeAsync(Token));
	}

	[Fact]
	[Trait("Case", "TC-BROKER-012")]
	public async Task DisconnectOfOneHandle_ClosesItsChannelsOnly()
	{
		BrokerServer server = await StartServerAsync();
		await StartBrokerAsync(server, Sharing);
		ISshConnection first = await ConnectAsync(server, Sharing);
		ISshConnection second = await ConnectAsync(server, Sharing);
		ISshChannel channel = await first.OpenChannelAsync("session", cancellationToken: Token);
		await using ISshRemoteProgram waiting = await _sessions.StartCommandAsync(channel, "wait", cancellationToken: Token);

		await first.DisconnectAsync(cancellationToken: Token);

		await (await server.ProgramAsync(0, Token)).Disposed.WaitAsync(Token);
		Assert.Equal("still\n", await RunAsync(second, "echo still"));
		Assert.Equal(1, server.Connections);
	}

	[Fact]
	[Trait("Case", "TC-BROKER-002")]
	public async Task ErrorOutputAndSignal_ComeThrough()
	{
		BrokerServer server = await StartServerAsync();
		await StartBrokerAsync(server, Sharing);
		ISshConnection connection = await ConnectAsync(server, Sharing);

		ISshChannel channel = await connection.OpenChannelAsync("session", cancellationToken: Token);
		await using ISshRemoteProgram failing = await _sessions.StartCommandAsync(channel, "error broken", cancellationToken: Token);
		using StreamReader errors = new(channel.GetExtendedDataStream(SshExtendedDataTypes.STANDARD_ERROR));
		Assert.Equal("broken", await errors.ReadToEndAsync(Token));
		Assert.Equal(0u, (await failing.Completion.WaitAsync(Token)).ExitStatus);

		ISshChannel second = await connection.OpenChannelAsync("session", cancellationToken: Token);
		await using ISshRemoteProgram killed = await _sessions.StartCommandAsync(second, "signal", cancellationToken: Token);
		Assert.Equal("TERM", (await killed.Completion.WaitAsync(Token)).SignalName);
	}

	// Far more than any window or buffer, so that each side has to grant again and again.
	[Fact]
	[Trait("Case", "TC-BROKER-016")]
	public async Task LargeTransfers_GoThroughBothWays()
	{
		const int LENGTH = 3 * 1024 * 1024;
		BrokerServer server = await StartServerAsync();
		SshBrokerOptions small = Sharing;
		small.MaximumBufferedBytes = 2 * 1024 * 1024;
		await StartBrokerAsync(server, small);
		ISshConnection connection = await ConnectAsync(server, small);

		string received = await RunAsync(connection, "bytes " + LENGTH);
		Assert.Equal(LENGTH, received.Length);
		Assert.Equal(-1, received.AsSpan().IndexOfAnyExcept('b'));

		ISshChannel channel = await connection.OpenChannelAsync("session", cancellationToken: Token);
		await using ISshRemoteProgram sink = await _sessions.StartCommandAsync(channel, "sink", cancellationToken: Token);
		await channel.Stream.WriteAsync(new byte[LENGTH], Token);
		await channel.CompleteWritesAsync(Token);
		using StreamReader output = new(channel.Stream);
		Assert.Equal("done\n", await output.ReadToEndAsync(Token));
	}

	[Fact]
	[Trait("Case", "TC-BROKER-014")]
	public async Task ServerThatEndsTheConnection_FailsTheCallsOfEveryClient()
	{
		BrokerServer server = await StartServerAsync();
		await StartBrokerAsync(server, Sharing);
		ISshConnection connection = await ConnectAsync(server, Sharing);
		ISshChannel channel = await connection.OpenChannelAsync("session", cancellationToken: Token);
		await using ISshRemoteProgram command = await _sessions.StartCommandAsync(channel, "wait", cancellationToken: Token);

		await server.DisconnectAllAsync(Token);

		await Assert.ThrowsAsync<SshDisconnectedException>(() => command.Completion.WaitAsync(Token));
		await connection.Closed.WaitAsync(Token);
		await Assert.ThrowsAsync<SshDisconnectedException>(async () => await connection.OpenChannelAsync("session", cancellationToken: Token));
		Assert.Equal("new\n", await RunAsync(await ConnectAsync(server, Sharing), "echo new"));
	}

	[Theory]
	[InlineData("unknown-type")]
	[InlineData("direction")]
	[InlineData("leftover")]
	[InlineData("short")]
	[InlineData("not-utf8")]
	[InlineData("empty-data")]
	[InlineData("error-data")]
	[InlineData("second-eof")]
	[InlineData("after-eof")]
	[InlineData("after-close")]
	[InlineData("unknown-connection")]
	[InlineData("beyond-window")]
	[InlineData("window-overflow")]
	[Trait("Case", "TC-BROKER-015")]
	public async Task ProtocolViolation_ClosesTheClient(string fault)
	{
		BrokerServer server = await StartServerAsync();
		await StartBrokerAsync(server, Sharing);
		await using RawBrokerClient raw = await RawBrokerClient.OpenAsync(_endpoint, Token);
		uint connection = await raw.ConnectTargetAsync();
		uint channel = await raw.ExecAsync(connection, "wait");
		PeerDataWriter Channel() => new PeerDataWriter().WriteUInt32(channel);

		switch (fault)
		{
			case "unknown-type":
				await raw.SendAsync(99, Channel());
				break;
			case "direction":
				await raw.SendAsync(RawBrokerClient.CONNECTED, Channel());
				break;
			case "leftover":
				await raw.SendAsync(RawBrokerClient.EOF, Channel().WriteUInt32(0));
				break;
			case "short":
				await raw.SendAsync(RawBrokerClient.WINDOW, Channel());
				break;
			case "not-utf8":
				await raw.SendAsync(RawBrokerClient.CONNECT, new PeerDataWriter().WriteUInt32(9).WriteString(new byte[] { 0xC3 }).WriteUInt32(22).WriteString("alice").WriteString(string.Empty).WriteString(string.Empty));
				break;
			case "empty-data":
				await raw.SendAsync(RawBrokerClient.DATA, Channel().WriteUInt32(0).WriteString(string.Empty));
				break;
			case "error-data":
				await raw.SendAsync(RawBrokerClient.DATA, Channel().WriteUInt32(1).WriteString("x"));
				break;
			case "second-eof":
				await raw.SendAsync(RawBrokerClient.EOF, Channel());
				await raw.SendAsync(RawBrokerClient.EOF, Channel());
				break;
			case "after-eof":
				await raw.SendAsync(RawBrokerClient.EOF, Channel());
				await raw.SendAsync(RawBrokerClient.DATA, Channel().WriteUInt32(0).WriteString("x"));
				break;
			case "after-close":
				await raw.SendAsync(RawBrokerClient.CLOSE, Channel());
				await raw.SendAsync(RawBrokerClient.WINDOW, Channel().WriteUInt32(1));
				break;
			case "unknown-connection":
				await raw.SendAsync(RawBrokerClient.OPEN, new PeerDataWriter().WriteUInt32(9).WriteUInt32(connection + 1).WriteString("session").WriteString(string.Empty));
				break;
			case "beyond-window":
				await raw.SendAsync(RawBrokerClient.DATA, Channel().WriteUInt32(0).WriteString(new byte[(64 * 1024) + 1]));
				break;
			default:
				await raw.SendAsync(RawBrokerClient.WINDOW, Channel().WriteUInt32(uint.MaxValue));
				break;
		}

		await raw.UntilClosedAsync();
		await (await server.ProgramAsync(0, Token)).Disposed.WaitAsync(Token);
	}

	[Fact]
	[Trait("Case", "TC-BROKER-016")]
	public async Task SilentOrSlowClient_IsClosed()
	{
		BrokerServer server = await StartServerAsync();
		await StartBrokerAsync(server, Sharing);
		await using RawBrokerClient silent = await RawBrokerClient.OpenAsync(_endpoint, Token);
		await using RawBrokerClient slow = await RawBrokerClient.OpenAsync(_endpoint, Token);
		await slow.ConnectTargetAsync();
		await slow.SendRawAsync([0, 0]);

		await AdvanceUntilAsync(Task.WhenAll(silent.UntilClosedAsync(), slow.UntilClosedAsync()), TimeSpan.FromSeconds(5));

		Assert.Empty(silent.Received);
		Assert.InRange(_time.GetUtcNow() - DateTimeOffset.UnixEpoch, TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(120));
	}

	// The standard error nobody reads takes part of the window, and the rest has to be granted all the same.
	[Fact]
	[Trait("Case", "TC-BROKER-016")]
	public async Task UnreadErrorOutput_DoesNotStallTheOutput()
	{
		BrokerServer server = await StartServerAsync();
		await StartBrokerAsync(server, Sharing);
		ISshConnection connection = await ConnectAsync(server, Sharing);

		Assert.Equal(400 * 1024, (await RunAsync(connection, "mixed")).Length);
	}

	// The output was read before the error output, which nobody reads, used up the window. What was read has to be
	// granted then, since no later read is coming to do it. The test is the broker, so that the order is this one.
	[Fact]
	[Trait("Case", "TC-BROKER-016")]
	public async Task DataThatUsesUpTheWindow_GrantsWhatWasReadBefore()
	{
		Assert.SkipWhen(OperatingSystem.IsWindows(), "The test makes the broker as a Unix domain socket.");
		BrokerServer server = await StartServerAsync();
		(NetworkStream broker, _, ISshChannel channel) = await OpenOnFakeBrokerAsync(server, window: 1024);
		await using NetworkStream owned = broker;
		_ = channel.GetExtendedDataStream(SshExtendedDataTypes.STANDARD_ERROR);
		Assert.Equal(1024u, await GrantedAsync(broker));

		await broker.WriteAsync(RawBrokerClient.Frame(RawBrokerClient.DATA, new PeerDataWriter().WriteUInt32(5).WriteUInt32(0).WriteString(new byte[100]).ToArray()), Token);
		await channel.Stream.ReadExactlyAsync(new byte[100], Token);
		await broker.WriteAsync(RawBrokerClient.Frame(RawBrokerClient.DATA, new PeerDataWriter().WriteUInt32(5).WriteUInt32(1).WriteString(new byte[924]).ToArray()), Token);

		Assert.Equal(100u, await GrantedAsync(broker));
	}

	// The error output fills the window and nobody reads it. The end of the output is not held by any window, so it
	// still has to arrive.
	[Fact]
	[Trait("Case", "TC-BROKER-016")]
	public async Task ErrorOutputThatFillsTheWindow_DoesNotHoldTheEnd()
	{
		BrokerServer server = await StartServerAsync();
		await StartBrokerAsync(server, Sharing);
		ISshConnection connection = await ConnectAsync(server, Sharing);
		ISshChannel channel = await connection.OpenChannelAsync("session", new SshChannelOptions { WindowSize = 4096 }, Token);
		await using ISshRemoteProgram program = await _sessions.StartCommandAsync(channel, "error " + new string('e', 4096), cancellationToken: Token);
		using StreamReader output = new(channel.Stream);

		Assert.Equal(string.Empty, await output.ReadToEndAsync(Token));
		Assert.Equal(0u, (await program.Completion.WaitAsync(Token)).ExitStatus);
	}

	// What a closed channel never passed on no longer counts as waiting.
	[Fact]
	[Trait("Case", "TC-BROKER-016")]
	public async Task RequestsOfClosedChannels_DoNotCountAgainstTheClient()
	{
		BrokerServer server = await StartServerAsync();
		await StartBrokerAsync(server, Sharing);
		await using RawBrokerClient raw = await RawBrokerClient.OpenAsync(_endpoint, Token);
		uint connection = await raw.ConnectTargetAsync();

		for (uint request = 100; request < 140; request++)
		{
			PeerDataReader opened = (await raw.OpenSessionAsync(connection, request)).Reader;
			opened.ReadUInt32();
			uint channel = opened.ReadUInt32();

			// The first waits for a server that never answers, the second for the first.
			for (int count = 0; count < 2; count++)
			{
				await raw.SendAsync(
					RawBrokerClient.REQUEST,
					new PeerDataWriter().WriteUInt32(channel).WriteString("exec").WriteBoolean(true).WriteString(new PeerDataWriter().WriteString("hang").ToArray()));
			}

			await raw.SendAsync(RawBrokerClient.CLOSE, new PeerDataWriter().WriteUInt32(channel));
			await raw.ReceiveAsync(RawBrokerClient.CLOSE);
		}

		Assert.Equal(1, server.Connections);
	}

	[Fact]
	[Trait("Case", "TC-BROKER-016")]
	public async Task RequestsThatAreNotAnswered_AreBounded()
	{
		BrokerServer server = await StartServerAsync();
		await StartBrokerAsync(server, Sharing);
		TaskCompletionSource<SshConnectionIdentity?> held = new(TaskCreationOptions.RunContinuationsAsynchronously);
		_resolver.Change = async (_, _) => await held.Task;
		await using RawBrokerClient raw = await RawBrokerClient.OpenAsync(_endpoint, Token);

		for (uint request = 1; request <= 64; request++)
		{
			await raw.SendAsync(RawBrokerClient.CONNECT, RawBrokerClient.Target(request));
		}

		while (_resolver.Calls < 64)
		{
			await Task.Delay(10, Token);
		}

		await raw.SendAsync(RawBrokerClient.CONNECT, RawBrokerClient.Target(65));
		await raw.UntilClosedAsync();
		held.SetResult(null);
	}

	[Fact]
	[Trait("Case", "TC-BROKER-016")]
	public async Task ClientsChannelsAndConnections_AreBounded()
	{
		BrokerServer server = await StartServerAsync();
		await StartBrokerAsync(server, Sharing);
		await using RawBrokerClient raw = await RawBrokerClient.OpenAsync(_endpoint, Token);
		uint connection = await raw.ConnectTargetAsync();

		for (uint request = 100; request < 132; request++)
		{
			Assert.Equal(RawBrokerClient.OPENED, (await raw.OpenSessionAsync(connection, request)).Type);
		}

		BrokerMessage beyond = await raw.OpenSessionAsync(connection, 132);
		Assert.Equal(RawBrokerClient.FAILED, beyond.Type);
		PeerDataReader failure = beyond.Reader;
		Assert.Equal(132u, failure.ReadUInt32());
		Assert.Equal(4u, failure.ReadUInt32());

		for (int index = 1; index < 32; index++)
		{
			await raw.ConnectTargetAsync($"host{index}.example");
		}

		await raw.SendAsync(RawBrokerClient.CONNECT, RawBrokerClient.Target(host: "host32.example"));
		Assert.Equal(6u, await FailureAsync(raw));
		Assert.Equal(32, server.Connections);

		List<RawBrokerClient> others = [];

		try
		{
			for (int index = 1; index < 64; index++)
			{
				others.Add(await RawBrokerClient.OpenAsync(_endpoint, Token));
			}

			// The last of them is within the limit and is served; the one after it is not.
			await others[^1].ConnectTargetAsync();
			await using RawBrokerClient over = await RawBrokerClient.OpenAsync(_endpoint, Token);
			await over.UntilClosedAsync();
			Assert.Empty(over.Received);
		}
		finally
		{
			foreach (RawBrokerClient other in others)
			{
				await other.DisposeAsync();
			}
		}
	}

	[Fact]
	[Trait("Case", "TC-BROKER-017")]
	public async Task ConnectionThatNeverHadAChannel_EndsAfterTheIdleTime()
	{
		BrokerServer server = await StartServerAsync();
		await StartBrokerAsync(server, Sharing);
		await using (await ConnectAsync(server, Sharing))
		{
		}

		Assert.Equal(1, server.Connections);

		await AdvanceUntilAsync(NoConnectionAsync(server), TimeSpan.FromMinutes(1));
	}

	[Theory]
	[InlineData(1024 * 1024)]
	[InlineData(0)]
	[Trait("Case", "TC-BROKER-017")]
	public async Task SettingBelowTheLeastValue_StopsTheStart(int buffered)
	{
		BrokerServer server = await StartServerAsync();
		SshBrokerOptions options = Sharing;
		options.MaximumBufferedBytes = buffered;
		SshBroker broker = Own(new SshBroker(options, server.Client, _resolver));

		await Assert.ThrowsAsync<SshBrokerException>(async () => await broker.StartAsync(Token));
		Assert.False(EndpointExists());
	}

	[Fact]
	[Trait("Case", "TC-BROKER-002")]
	public async Task Registration_SharesOneConnectionThroughItsOwnClient()
	{
		BrokerServer server = await StartServerAsync();
		await using ServiceProvider services = Register(server, out _);
		SshBroker broker = services.GetRequiredService<SshBroker>();
		await broker.StartAsync(Token);
		SshBrokerClient client = services.GetRequiredService<SshBrokerClient>();

		Assert.Equal("one\n", await RunAsync(Own(await client.ConnectAsync(Target(), Token)), "echo one"));
		Assert.Equal("two\n", await RunAsync(Own(await client.ConnectAsync(Target(), Token)), "echo two"));
		Assert.Equal(1, server.Connections);
	}

	// Such a handler would take the channels a server opens on a shared connection.
	[Fact]
	[Trait("Case", "TC-BROKER-018")]
	public async Task Registration_RefusesAClientWithAHandlerForTheServersChannels()
	{
		BrokerServer server = await StartServerAsync();
		await using ServiceProvider services = Register(server, out ISshClientBuilder own);
		ServiceCollection with = new();
		with.AddSingleton<ISshBrokerTargetResolver>(_resolver);
		with.AddSshBroker(options => options.Enabled = true).ConfigureChannels(channels => channels.AddChannelHandler(BrokerServer.OWNER, server));
		await using ServiceProvider refused = with.BuildServiceProvider();

		Assert.Throws<InvalidOperationException>(() => refused.GetRequiredService<SshBroker>());
		Assert.NotNull(services.GetRequiredService<SshBroker>());
		Assert.NotNull(own);
	}

	// What a client is sent is checked like what the broker is sent.
	[Theory]
	[InlineData("version")]
	[InlineData("unknown-type")]
	[InlineData("request-wants-reply")]
	[InlineData("request-outside-the-list")]
	[InlineData("unknown-channel")]
	[InlineData("beyond-window")]
	[InlineData("reply-not-asked")]
	[Trait("Case", "TC-BROKER-015")]
	public async Task ClientSentABadMessage_ClosesTheEndpoint(string fault)
	{
		Assert.SkipWhen(OperatingSystem.IsWindows(), "The test makes the broker as a Unix domain socket.");
		BrokerServer server = await StartServerAsync();
		(NetworkStream broker, ISshConnection connection, ISshChannel channel) = await OpenOnFakeBrokerAsync(server, window: 1024);
		await using NetworkStream owned = broker;

		PeerDataWriter Channel(uint number = 5) => new PeerDataWriter().WriteUInt32(number);
		byte[] bad = fault switch
		{
			"version" => RawBrokerClient.Frame(RawBrokerClient.EOF, Channel().ToArray(), version: 2),
			"unknown-type" => RawBrokerClient.Frame(99, Channel().ToArray()),
			"request-wants-reply" => RawBrokerClient.Frame(RawBrokerClient.REQUEST, Channel().WriteString("exit-status").WriteBoolean(true).WriteString(new PeerDataWriter().WriteUInt32(0).ToArray()).ToArray()),
			"request-outside-the-list" => RawBrokerClient.Frame(RawBrokerClient.REQUEST, Channel().WriteString("exec").WriteBoolean(false).WriteString(string.Empty).ToArray()),
			"unknown-channel" => RawBrokerClient.Frame(RawBrokerClient.EOF, Channel(6).ToArray()),
			"beyond-window" => RawBrokerClient.Frame(RawBrokerClient.DATA, Channel().WriteUInt32(0).WriteString(new byte[1025]).ToArray()),
			_ => RawBrokerClient.Frame(RawBrokerClient.REPLY, Channel().WriteBoolean(true).ToArray()),
		};
		await broker.WriteAsync(bad, Token);

		await connection.Closed.WaitAsync(Token);
		await channel.Closed.WaitAsync(Token);
		byte[] left = new byte[4096];

		while (await broker.ReadAsync(left, Token) > 0)
		{
			// The window the client granted comes first.
		}
	}

	// The test is the broker: it answers a CONNECT and an OPEN, and gives the channel the number 5.
	private async Task<(NetworkStream Broker, ISshConnection Connection, ISshChannel Channel)> OpenOnFakeBrokerAsync(BrokerServer server, uint window)
	{
		MakeEndpointFolder();
		using Socket listener = new(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
		listener.Bind(new UnixDomainSocketEndPoint(_endpoint));
		OwnerOnly(_endpoint);
		listener.Listen();
		SshBrokerClient client = new(Sharing, server.Client, _resolver);
		Task<ISshConnection> connecting = client.ConnectAsync(Target(), Token).AsTask();
		NetworkStream broker = new(await listener.AcceptAsync(Token), ownsSocket: true);
		await ReadMessageAsync(broker);
		PeerDataWriter connected = new PeerDataWriter().WriteUInt32(1).WriteUInt32(1);

		for (int name = 0; name < 8; name++)
		{
			connected.WriteString("name");
		}

		await broker.WriteAsync(RawBrokerClient.Frame(RawBrokerClient.CONNECTED, connected.ToArray()), Token);
		ISshConnection connection = Own(await connecting);
		Task<ISshChannel> opening = connection.OpenChannelAsync("session", new SshChannelOptions { WindowSize = window }, Token).AsTask();
		PeerDataReader open = (await ReadMessageAsync(broker)).Reader;
		await broker.WriteAsync(RawBrokerClient.Frame(RawBrokerClient.OPENED, new PeerDataWriter().WriteUInt32(open.ReadUInt32()).WriteUInt32(5).ToArray()), Token);

		return (broker, connection, await opening);
	}

	private async Task<uint> GrantedAsync(Stream stream)
	{
		BrokerMessage window = await ReadMessageAsync(stream);
		Assert.Equal(RawBrokerClient.WINDOW, window.Type);
		PeerDataReader fields = window.Reader;
		Assert.Equal(5u, fields.ReadUInt32());

		return fields.ReadUInt32();
	}

	private async Task<BrokerMessage> ReadMessageAsync(Stream stream)
	{
		byte[] header = new byte[6];
		await stream.ReadExactlyAsync(header, Token);
		byte[] fields = new byte[System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(header) - 2];
		await stream.ReadExactlyAsync(fields, Token);

		return new BrokerMessage(header[5], fields);
	}

	private ServiceProvider Register(BrokerServer server, out ISshClientBuilder own)
	{
		ServiceCollection services = new();
		services.AddSingleton<ISshBrokerTargetResolver>(_resolver);
		own = services.AddSshBroker(options =>
		{
			options.Enabled = true;
			options.Endpoint = _endpoint;
			options.AllowElevated = Environment.IsPrivilegedProcess;
		});
		own.ConfigureTransport(transport => transport.UseCarrierConnector(BrokerServer.OWNER, server));

		return services.BuildServiceProvider();
	}

	// The code of the FAILED that answers the message sent last.
	private static async Task<uint> FailureAsync(RawBrokerClient raw)
	{
		PeerDataReader failure = (await raw.ReceiveAsync(RawBrokerClient.FAILED)).Reader;
		failure.ReadUInt32();

		return failure.ReadUInt32();
	}

	private async Task NoConnectionAsync(BrokerServer server)
	{
		while (server.Connections > 0)
		{
			await Task.Delay(10, Token);
		}
	}

	// Moves the clock until the task is done; the timers it waits for are made while it runs.
	private async Task AdvanceUntilAsync(Task done, TimeSpan step)
	{
		while (!done.IsCompleted)
		{
			await Task.Delay(100, Token);

			if (!done.IsCompleted)
			{
				_time.Advance(step);
			}
		}

		await done;
	}

	private sealed class AcceptAll : ISshUnknownHostKeyPolicy
	{
		public ValueTask<bool> AcceptAsync(SshHostKeyContext context, CancellationToken cancellationToken = default) => ValueTask.FromResult(true);
	}
}
