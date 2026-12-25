// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Sockets;
using System.Security.Cryptography;

using GoldBull.Ssh.Audit.Tests.Doubles;
using GoldBull.Ssh.Client.Authentication;
using GoldBull.Ssh.Server.Authorization;
using GoldBull.Ssh.Server.Features;
using GoldBull.Ssh.Server.Handlers;
using GoldBull.Ssh.Server.Policy;
using GoldBull.Ssh.Sftp.Client;
using GoldBull.Ssh.Tunnels.Tcp;

namespace GoldBull.Ssh.Audit.Tests;

/// <summary>What a client records of its own sessions, and what the other kinds of request give on a server.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Collection(SessionGroup.NAME)]
public sealed class AuditSessionTests : IDisposable
{
	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public AuditSessionTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	private static string Fingerprint(SshPublicKey key) => "SHA256:" + Convert.ToBase64String(SHA256.HashData(key.Blob.Span)).TrimEnd('=');

	[Fact]
	[Trait("Case", "TC-AUDIT-039")]
	public async Task ClientSession_GivesOneEventForEachStepWithTheConnection()
	{
		RecordingSink sink = new();
		await using AuditHost host = await AuditHost.StartAsync(new AuditSettings { ClientSink = sink }, Token);

		await using (ISshConnection connection = await host.ConnectAsync(Token))
		{
			await AuditHost.RunAsync(connection, "true", Token);
			await connection.DisconnectAsync(cancellationToken: Token);
		}

		IReadOnlyList<SshAuditEvent> events = await sink.WaitForAsync(SshAuditEventTypes.DISCONNECT, Token);
		Assert.Equal(
			[
				SshAuditEventTypes.CONNECTION, SshAuditEventTypes.KEY_EXCHANGE, SshAuditEventTypes.AUTHENTICATION,
				SshAuditEventTypes.CHANNEL, SshAuditEventTypes.COMMAND, SshAuditEventTypes.DISCONNECT,
			],
			events.Select(static item => item.Type));
		Assert.Single(events.Select(static item => item.ConnectionId).Distinct());
		Assert.NotNull(events[0].ConnectionId);
		Assert.Equal([1L, 2, 3, 4, 5, 6], events.Select(static item => item.Sequence));
		Assert.All(events, static item => Assert.Equal(AuditHost.USER, item.UserName));
		Assert.All(events, static item => Assert.Equal(InMemoryListener.Source, item.LocalEndPoint));
		Assert.NotNull(events[1].Algorithms);
		Assert.StartsWith("SHA256:", events[1].KeyFingerprint, StringComparison.Ordinal);
		Assert.Equal("password", events[2].Method);
		Assert.Equal("true", events[4].Target);
		Assert.Equal(SshDisconnectReason.ByApplication, events[5].DisconnectReason);
	}

	[Fact]
	[Trait("Case", "TC-AUDIT-039")]
	public async Task ClientSessionOnACarrierTheServerOpened_IsRecordedLikeAnyOther()
	{
		RecordingSink sink = new();
		await using AuditHost host = await AuditHost.StartAsync(new AuditSettings { ClientSink = sink }, Token);

		await using (ISshConnection connection = await host.ConnectCallHomeAsync(Token))
		{
			await connection.DisconnectAsync(cancellationToken: Token);
		}

		IReadOnlyList<SshAuditEvent> events = await sink.WaitForAsync(SshAuditEventTypes.DISCONNECT, Token);
		Assert.Equal(
			[SshAuditEventTypes.CONNECTION, SshAuditEventTypes.KEY_EXCHANGE, SshAuditEventTypes.AUTHENTICATION, SshAuditEventTypes.DISCONNECT],
			events.Select(static item => item.Type));
		Assert.Single(events.Select(static item => item.ConnectionId).Distinct());
		Assert.Equal(AuditHost.USER, events[2].UserName);
	}

	[Fact]
	[Trait("Case", "TC-AUDIT-003")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Each key owns the key it is given.")]
	public async Task ClientPublicKeyAttempts_NameTheKeyOfEach()
	{
		using SshEcdsaPrivateKey wrong = new(ECDsa.Create(ECCurve.NamedCurves.nistP256));
		using SshEcdsaPrivateKey right = new(ECDsa.Create(ECCurve.NamedCurves.nistP256));
		RecordingSink sink = new();
		AuditSettings settings = new()
		{
			ClientSink = sink,
			Server = builder => builder.ConfigureAuthentication(
				authentication => authentication.UseAuthorizedKeyStore(AuditHost.OWNER, new AuthorizedKeys(right.PublicKey))),
		};
		await using AuditHost host = await AuditHost.StartAsync(settings, Token);

		await using ISshConnection connection = await host.ConnectAsync(
			Token,
			new SshPublicKeyAuthenticationMethod(wrong),
			new SshPublicKeyAuthenticationMethod(right));

		SshAuditEvent[] attempts = [.. sink.Events.Where(static item => item.Type == SshAuditEventTypes.AUTHENTICATION)];
		Assert.Equal([SshAuditOutcome.Failure, SshAuditOutcome.Success], attempts.Select(static item => item.Outcome));
		Assert.Equal([Fingerprint(wrong.PublicKey), Fingerprint(right.PublicKey)], attempts.Select(static item => item.KeyFingerprint));
	}

	[Fact]
	[Trait("Case", "TC-AUDIT-001")]
	public async Task RemoteForwarding_IsRecordedOnBothSides()
	{
		RecordingSink server = new();
		RecordingSink client = new();
		AuditSettings settings = new()
		{
			Sinks = [server],
			ClientSink = client,
			Client = static builder => builder.ConfigureForwarding(static forwarding => forwarding.AddTcpForwarding(AuditHost.OWNER)),
		};
		await using AuditHost host = await AuditHost.StartAsync(settings, Token);
		await using ISshConnection connection = await host.ConnectAsync(Token);
		using TcpListener target = new(IPAddress.Loopback, 0);
		target.Start();

		await using SshTcpForwarding forwarding = await connection.ForwardRemoteTcpAsync(
			new SshForwardingEndpoint("127.0.0.1", 0),
			new SshForwardingEndpoint("127.0.0.1", ((IPEndPoint)target.LocalEndpoint).Port),
			Token);
		using TcpClient caller = new();
		await caller.ConnectAsync(IPAddress.Loopback, forwarding.Binding.Port, Token);

		IReadOnlyList<SshAuditEvent> events = await server.WaitAsync(
			static seen => seen.Count(static item => item.Type == SshAuditEventTypes.FORWARDING) == 2, Token);
		Assert.Equal(["listen", "accept"], events.Where(static item => item.Type == SshAuditEventTypes.FORWARDING).Select(static item => item.Action));
		SshAuditEvent asked = Assert.Single(client.Events, static item => item.Type == SshAuditEventTypes.FORWARDING);
		Assert.Equal("127.0.0.1:0", asked.Target);
	}

	[Fact]
	[Trait("Case", "TC-AUDIT-002")]
	public async Task DeniedForwarding_IsRecordedAsADecision()
	{
		RecordingSink sink = new();
		AuditSettings settings = new() { Sinks = [sink], DeniesForwarding = static _ => true };
		await using AuditHost host = await AuditHost.StartAsync(settings, Token);
		await using ISshConnection connection = await host.ConnectAsync(Token);

		await Assert.ThrowsAsync<SshChannelOpenException>(() => AuditHost.EchoThroughForwardingAsync(connection, "ping"u8.ToArray(), Token));

		SshAuditEvent denied = Assert.Single(sink.Events, static item => item.Type == SshAuditEventTypes.POLICY_DECISION);
		Assert.Equal(SshAuditOutcome.Denied, denied.Outcome);
		Assert.Equal("forward-connect", denied.Action);
		Assert.StartsWith("127.0.0.1:", denied.Target, StringComparison.Ordinal);
		Assert.DoesNotContain(sink.Events, static item => item.Type == SshAuditEventTypes.FORWARDING);
	}

	[Fact]
	[Trait("Case", "TC-AUDIT-002")]
	public async Task DeniedPath_IsRecordedAsADecisionAndNotAsAFileOperation()
	{
		RecordingSink sink = new();
		AuditSettings settings = new()
		{
			Sinks = [sink],
			Server = static server => server.AddPathPolicy(AuditHost.OWNER, "keep", new NoDelete()),
		};
		await using AuditHost host = await AuditHost.StartAsync(settings, Token);
		await File.WriteAllTextAsync(Path.Combine(host.Root, "victim"), "x", Token);
		await using ISshConnection connection = await host.ConnectAsync(Token);
		await using ISshSftpClient files = await host.Sftp.OpenAsync(connection, Token);

		await Assert.ThrowsAnyAsync<SshException>(async () => await files.RemoveFileAsync("/victim", Token));

		SshAuditEvent denied = Assert.Single(sink.Events, static item => item.Type == SshAuditEventTypes.POLICY_DECISION);
		Assert.Equal(SshAuditOutcome.Denied, denied.Outcome);
		Assert.Equal(nameof(SshPathOperation.Delete), denied.Action);
		Assert.Equal("/victim", denied.Target);
		Assert.DoesNotContain(sink.Events, static item => item.Type == SshAuditEventTypes.FILE_OPERATION);
	}

	[Fact]
	[Trait("Case", "TC-AUDIT-001")]
	public async Task Shell_IsRecordedAsACommand()
	{
		RecordingSink sink = new();
		AuditSettings settings = new()
		{
			Sinks = [sink],
			Server = static server => server.UseShellHandler(AuditHost.OWNER, new Shell()),
		};
		await using AuditHost host = await AuditHost.StartAsync(settings, Token);
		await using ISshConnection connection = await host.ConnectAsync(Token);
		await using ISshChannel channel = await connection.OpenChannelAsync("session", cancellationToken: Token);

		Assert.True(await channel.SendRequestAsync(new SshRequest("shell", ReadOnlyMemory<byte>.Empty, WantReply: true), Token));

		SshAuditEvent started = Assert.Single(sink.Events, static item => item.Type == SshAuditEventTypes.COMMAND);
		Assert.Equal("shell", started.Action);
		Assert.Null(started.Target);
	}

	[Fact]
	[Trait("Case", "TC-AUDIT-002")]
	public async Task RefusedAttempt_IsRecordedAsALockout()
	{
		RecordingSink sink = new();
		AuditSettings settings = new()
		{
			Sinks = [sink],
			Server = static server => server.UseAttemptGuard(AuditHost.OWNER, new LockedOut()),
		};
		await using AuditHost host = await AuditHost.StartAsync(settings, Token);

		await Assert.ThrowsAnyAsync<SshException>(async () => await host.ConnectAsync(Token));

		IReadOnlyList<SshAuditEvent> events = await sink.WaitForAsync(SshAuditEventTypes.DISCONNECT, Token);
		SshAuditEvent locked = Assert.Single(events, static item => item.Type == SshAuditEventTypes.LOCKOUT);
		Assert.Equal(SshAuditOutcome.Denied, locked.Outcome);
		Assert.Equal(AuditHost.USER, locked.UserName);
		Assert.Equal(InMemoryListener.Source, locked.RemoteEndPoint);
		Assert.Equal(SshDisconnectReason.HostNotAllowedToConnect, events[^1].DisconnectReason);
	}

	private sealed class NoDelete : ISshPathPolicy
	{
		public ValueTask<SshAuthorizationDecision> AuthorizeAsync(SshPathRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(request.Operation == SshPathOperation.Delete ? SshAuthorizationDecision.Deny : SshAuthorizationDecision.Abstain);
	}

	private sealed class Shell : ISshShellHandler
	{
		public async ValueTask<ISshSessionProgram> StartAsync(ISshServerSession session, CancellationToken cancellationToken = default) =>
			await new Commands().StartAsync(session, Commands.WAIT, cancellationToken);
	}

	// Lets the address connect and takes no attempt of the user from it.
	private sealed class LockedOut : ISshAttemptGuard
	{
		public ValueTask<SshAttemptVerdict> CheckAsync(SshAuthenticationAttempt attempt, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshAttemptVerdict(Allowed: attempt.UserName != AuditHost.USER, TimeSpan.Zero));

		public ValueTask RecordAsync(
			SshAuthenticationAttempt attempt,
			SshServerAuthenticationDecision outcome,
			CancellationToken cancellationToken = default) => ValueTask.CompletedTask;
	}
}
