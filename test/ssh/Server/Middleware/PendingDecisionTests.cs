// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

// Specification: none (GoldBull design).

using System.Buffers;

using GoldBull.Ssh.Protocol.Connection;
using GoldBull.Ssh.Server.Doubles;
using GoldBull.Ssh.Server.Features;
using GoldBull.Ssh.Server.Policy;
using GoldBull.Ssh.Server.Separation;
using GoldBull.Ssh.Server.Separation.Protocol;
using GoldBull.Ssh.Server.Separation.Remote;
using GoldBull.Ssh.Server.TestKit;
using GoldBull.Ssh.Tunnels.Tcp;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Server.Middleware;

/// <summary>A connection whose open or request is held for approval is not idle; one that only runs something is.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Doubles live as long as the server of the test.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PendingDecisionTests : IDisposable
{
	private const string SUBSYSTEM = "quiet@tests.invalid";
	private const string PING = "made-up@tests.invalid";
	private static readonly TimeSpan _idle = TimeSpan.FromMinutes(1);

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly HeldApprover _approver = new();

	public PendingDecisionTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(60));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	[Fact]
	[Trait("Case", "TC-MWFIX-013")]
	public async Task HeldChannelOpen_IsNotIdle()
	{
		await using PinnedServer server = await StartAsync(Token);
		ClientPeer client = await server.LoginAsync(Token);
		server.Trail.Decides = static request => request.Kind == SshAuthorizationKind.ChannelOpen
			? SshAuthorizationDecision.RequireApproval
			: SshAuthorizationDecision.Allow;

		Task<ISshChannel> open = client.Connection.OpenChannelAsync(SshChannelTypes.SESSION, cancellationToken: Token).AsTask();
		await PassTheLimitAsync(server, client, Token);
		_approver.Answer(approved: true);

		await using ISshChannel session = await open;
		await RoundTripAsync(client, Token);
	}

	[Fact]
	[Trait("Case", "TC-MWFIX-014")]
	public async Task HeldChannelRequest_IsNotIdle()
	{
		await using PinnedServer server = await StartAsync(Token);
		ClientPeer client = await server.LoginAsync(Token);
		await using ISshChannel session = await client.Connection.OpenChannelAsync(SshChannelTypes.SESSION, cancellationToken: Token);
		server.Trail.Decides = static request => request.RequestName == "exec"
			? SshAuthorizationDecision.RequireApproval
			: SshAuthorizationDecision.Allow;

		Task<bool> reply = session.SendRequestAsync(SshSessionRequests.Command("date"), Token).AsTask();
		await PassTheLimitAsync(server, client, Token);
		_approver.Answer(approved: true);

		Assert.True(await reply);
		Assert.Single(server.Handlers.Started);
		await RoundTripAsync(client, Token);
	}

	[Fact]
	[Trait("Case", "TC-MWFIX-015")]
	public async Task HeldListenWithNoChannel_IsNotIdle()
	{
		await using PinnedServer server = await StartAsync(Token);
		ClientPeer client = await server.LoginAsync(Token);
		server.Trail.Forwards = static _ => SshForwardingDecision.RequireApproval;

		Task<bool> reply = Forward.ListenAsync(client.Connection, cancellationToken: Token);
		await PassTheLimitAsync(server, client, Token);
		_approver.Answer(approved: true);

		Assert.True(await reply);
		await RoundTripAsync(client, Token);
	}

	[Fact]
	[Trait("Case", "TC-MWFIX-016")]
	public async Task HeldDecisionInSeparatedMode_IsNotIdle()
	{
		// The network process runs on the system clock, so the limit is short and also waited for.
		TimeSpan limit = TimeSpan.FromSeconds(3);
		await using PinnedServer server = await StartAsync(limit, builder => SeparatedTestServers.Separate(builder.Services), Token);
		ClientPeer client = await server.LoginAsync(Token);
		server.Trail.Decides = static request => request.Kind == SshAuthorizationKind.ChannelOpen
			? SshAuthorizationDecision.RequireApproval
			: SshAuthorizationDecision.Allow;

		Task<ISshChannel> open = client.Connection.OpenChannelAsync(SshChannelTypes.SESSION, cancellationToken: Token).AsTask();
		await _approver.Asked.WaitAsync(Token);
		// The monitor's clock and then the network process's both pass the limit.
		server.Time.Advance(limit * 2);
		await Task.Delay(limit + TimeSpan.FromSeconds(2), Token);
		Assert.False(client.Connection.Closed.IsCompleted);
		_approver.Answer(approved: true);

		await using ISshChannel session = await open;
		await RoundTripAsync(client, Token);
	}

	[Fact]
	[Trait("Case", "TC-MWFIX-017")]
	public async Task IdleTimeCountsAgainAfterARefusal()
	{
		await using PinnedServer server = await StartAsync(Token);
		ClientPeer client = await server.LoginAsync(Token);
		server.Trail.Decides = static request => request.Kind == SshAuthorizationKind.ChannelOpen
			? SshAuthorizationDecision.RequireApproval
			: SshAuthorizationDecision.Allow;

		Task<ISshChannel> open = client.Connection.OpenChannelAsync(SshChannelTypes.SESSION, cancellationToken: Token).AsTask();
		await PassTheLimitAsync(server, client, Token);
		_approver.Answer(approved: false);
		await Assert.ThrowsAsync<SshChannelOpenException>(() => open);
		server.Time.Advance(_idle);

		await client.Connection.Closed.WaitAsync(Token);
	}

	[Fact]
	[Trait("Case", "TC-MWFIX-018")]
	public async Task IdleRunningSubsystem_StillTimesOut()
	{
		Assert.SkipWhen(SeparatedTestServers.Asked, "The limit of what runs in the network process is that process's, which keeps its own clock.");

		await using PinnedServer server = await StartAsync(_idle, static builder => builder.Services.AddSingleton<ISshSubsystem>(new Quiet()), Token);
		ClientPeer client = await server.LoginAsync(Token);
		server.Trail.Decides = static request => request.RequestName == "subsystem"
			? SshAuthorizationDecision.RequireApproval
			: SshAuthorizationDecision.Allow;
		await using ISshChannel session = await client.Connection.OpenChannelAsync(SshChannelTypes.SESSION, cancellationToken: Token);
		Task<bool> reply = session.SendRequestAsync(SshSessionRequests.Subsystem(SUBSYSTEM), Token).AsTask();
		await _approver.Asked.WaitAsync(Token);
		_approver.Answer(approved: true);
		Assert.True(await reply);

		server.Time.Advance(_idle);

		await client.Connection.Closed.WaitAsync(Token);
	}

	[Theory]
	[Trait("Case", "TC-MWFIX-022")]
	[InlineData(false)]
	[InlineData(true)]
	public async Task RefusedRequest_IsNoActivity(bool separated)
	{
		await using PinnedServer server = await StartAsync(_idle, builder =>
		{
			if (separated)
			{
				SeparatedTestServers.Separate(builder.Services);
			}
		}, Token);
		ClientPeer client = await server.LoginAsync(Token);
		server.Trail.Forwards = static _ => SshForwardingDecision.RequireApproval;
		// The login ends before the server's connection is there, and an answer shows that it is.
		await RoundTripAsync(client, Token);
		server.Time.Advance(_idle * 0.6);

		Task<bool> reply = Forward.ListenAsync(client.Connection, cancellationToken: Token);
		await _approver.Asked.WaitAsync(Token);
		_approver.Answer(approved: false);
		Assert.False(await reply);
		server.Time.Advance(_idle * 0.6);

		await client.Connection.Closed.WaitAsync(Token);
	}

	[Fact]
	[Trait("Case", "TC-MWFIX-022")]
	public async Task RequestWithNoApprover_IsNoActivity()
	{
		ManualTimeProvider time = new();
		await using ServerHost host = await ServerHost.StartAsync(
			Token,
			builder =>
			{
				builder.ConfigureForwarding(static forwarding =>
				{
					_ = forwarding.AddTcpForwarding(ServerHost.OWNER);
					_ = forwarding.AddForwardingPolicy(ServerHost.OWNER, "holding", new Holding());
				});
				builder.ConfigureTransport(static transport => transport.UpdateLimits(ServerHost.OWNER, static limits => limits.ConnectionIdleTimeout = _idle));
			},
			time);
		await using ClientPeer client = await ClientPeer.LoginAsync(host.Listener.Connect(), Token);
		await RoundTripAsync(client, Token);
		time.Advance(_idle * 0.6);

		Assert.False(await Forward.ListenAsync(client.Connection, cancellationToken: Token));
		time.Advance(_idle * 0.6);

		await client.Connection.Closed.WaitAsync(Token);
	}

	[Fact]
	[Trait("Case", "TC-MWFIX-023")]
	public async Task RepeatedRefusedRequests_InSeparatedMode_EndAsIdle()
	{
		// The network process runs on the system clock, so the limit is short and waited for.
		TimeSpan limit = TimeSpan.FromSeconds(3);
		await using PinnedServer server = await StartAsync(limit, static builder => SeparatedTestServers.Separate(builder.Services), Token);
		ClientPeer client = await server.LoginAsync(Token);
		server.Trail.Forwards = static _ => SshForwardingDecision.Deny;

		for (int sent = 0; sent < 12 && !client.Connection.Closed.IsCompleted; sent++)
		{
			try
			{
				Assert.False(await Forward.ListenAsync(client.Connection, cancellationToken: Token));
			}
			catch (SshException)
			{
				break;
			}

			_ = await Task.WhenAny(client.Connection.Closed, Task.Delay(limit / 3, Token));
		}

		// It ended while the requests went on, which were sent for several times the limit.
		Assert.True(client.Connection.Closed.IsCompleted);
	}

	[Theory]
	[Trait("Case", "TC-MWFIX-024")]
	[InlineData(false)]
	[InlineData(true)]
	public async Task OverlappingHeldRequests_EndAtTheBound(bool separated)
	{
		SilentApprover silent = new();
		await using PinnedServer server = await StartAsync(_idle, builder =>
		{
			Silence(builder, silent, _idle);

			if (separated)
			{
				SeparatedTestServers.Separate(builder.Services);
			}
		}, Token);
		ClientPeer client = await server.LoginAsync(Token);
		server.Trail.Forwards = static _ => SshForwardingDecision.RequireApproval;
		List<Task> sent = [];

		// Each is asked half a limit after the one before and held for a whole one, so that one is always pending. The
		// connection may stay for the idle timeout and one approval timeout, and these go on for twice that.
		for (int number = 0; number < 8 && !client.Connection.Closed.IsCompleted; number++)
		{
			sent.Add(Forward.ListenAsync(client.Connection, (uint)(8022 + number), cancellationToken: Token));
			await Task.WhenAny(silent.Asked(Token), client.Connection.Closed);
			server.Time.Advance(_idle * 0.5);
			// What the timer does, and the monitor's wait on the clock, happen off this thread.
			_ = await Task.WhenAny(client.Connection.Closed, Task.Delay(TimeSpan.FromMilliseconds(200), Token));
		}

		await client.Connection.Closed.WaitAsync(TimeSpan.FromSeconds(5), Token);
		_ = await Task.WhenAny(Task.WhenAll(sent));
	}

	[Fact]
	[Trait("Case", "TC-MWFIX-024")]
	public async Task OverlappingHeldRequests_EndAtTheBound_InTheNetworkProcess()
	{
		// The network process runs on the system clock, so the times are short and waited for. The monitor's clock stands.
		TimeSpan limit = TimeSpan.FromSeconds(3);
		SilentApprover silent = new();
		await using PinnedServer server = await StartAsync(limit, builder =>
		{
			Silence(builder, silent, limit);
			SeparatedTestServers.Separate(builder.Services);
		}, Token);
		ClientPeer client = await server.LoginAsync(Token);
		server.Trail.Forwards = static _ => SshForwardingDecision.RequireApproval;
		List<Task> sent = [];

		for (int number = 0; number < 15 && !client.Connection.Closed.IsCompleted; number++)
		{
			sent.Add(Forward.ListenAsync(client.Connection, (uint)(8022 + number), cancellationToken: Token));
			_ = await Task.WhenAny(client.Connection.Closed, Task.Delay(limit / 3, Token));
		}

		Assert.True(client.Connection.Closed.IsCompleted);
		_ = await Task.WhenAny(Task.WhenAll(sent));
	}

	[Theory]
	[Trait("Case", "TC-MWFIX-025")]
	[InlineData(false)]
	[InlineData(true)]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Disposed below.")]
	public async Task FileAndServiceOperations_AreHeldUntilTheAnswer(bool service)
	{
		(InMemoryCarrier network, InMemoryCarrier monitor) = InMemoryCarrier.CreatePair();
		await using (network)
		await using (monitor)
		{
			SshRemoteAuthority authority = new(network.Stream, new SshMonitorSettings());
			Noted hold = new();
			authority.Held = () =>
			{
				hold.Take();

				return hold;
			};
			Task reading = authority.RunAsync(Token);

			Task<ReadOnlyMemory<byte>?> asked = service
				? authority.AskServiceAsync("files@tests.invalid", new byte[] { 1 }, Token).AsTask()
				: authority.AskFilesAsync(new byte[] { 1 }, Token).AsTask();
			SshMonitorMessage request = (await SshMonitorCodec.ReadAsync(monitor.Stream, SshMonitorSender.NetworkProcess, Token))!;

			Assert.False(hold.Ended);
			Assert.True(hold.Taken);

			ArrayBufferWriter<byte> frame = new();
			SshMonitorCodec.Write(
				service
					? new SshMonitorServiceResult { Correlation = request.Correlation, Result = [2] }
					: new SshMonitorSftpResult { Correlation = request.Correlation, Result = [2] },
				frame);
			await monitor.Stream.WriteAsync(frame.WrittenMemory, Token);
			await monitor.Stream.FlushAsync(Token);

			Assert.NotNull(await asked);
			Assert.True(hold.Ended);
			await monitor.CompleteWritesAsync(Token);
			_ = await Task.WhenAny(reading);
			authority.CloseLink();
		}
	}

	private static void Silence(ISshServerBuilder builder, SilentApprover approver, TimeSpan approvalTimeout)
	{
		builder.UseApprover(ServerHost.OWNER, approver);
		builder.UpdateServerOptions(ServerHost.OWNER, options => options.ApprovalTimeout = approvalTimeout);
	}

	private Task<PinnedServer> StartAsync(CancellationToken cancellationToken = default) => StartAsync(_idle, configure: null, cancellationToken);

	private Task<PinnedServer> StartAsync(TimeSpan idle, Action<ISshServerBuilder>? configure, CancellationToken cancellationToken = default) => PinnedServer.StartAsync(builder =>
	{
		builder.UseApprover(ServerHost.OWNER, _approver);
		builder.UpdateServerOptions(ServerHost.OWNER, static options => options.ApprovalTimeout = TimeSpan.FromHours(1));
		builder.ConfigureTransport(transport => transport.UpdateLimits(ServerHost.OWNER, limits => limits.ConnectionIdleTimeout = idle));
		configure?.Invoke(builder);
	}, cancellationToken: cancellationToken);

	// The request is taken and the limit passes; what would end the connection has had its turn once a request is answered.
	private async Task PassTheLimitAsync(PinnedServer server, ClientPeer client, CancellationToken cancellationToken = default)
	{
		await _approver.Asked.WaitAsync(cancellationToken);
		server.Time.Advance(_idle * 2);
		// A disconnect for silence is sent off the timer, so it is given a moment.
		await Task.Delay(TimeSpan.FromMilliseconds(200), cancellationToken);
		Assert.False(client.Connection.Closed.IsCompleted);
	}

	private static async Task RoundTripAsync(ClientPeer client, CancellationToken cancellationToken = default) =>
		await client.Connection.SendGlobalRequestAsync(new SshRequest(PING, default, WantReply: true), cancellationToken);

	private sealed class HeldApprover : ISshApprover
	{
		private readonly TaskCompletionSource _asked = new(TaskCreationOptions.RunContinuationsAsynchronously);
		private readonly TaskCompletionSource<bool> _answer = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public Task Asked => _asked.Task;

		public void Answer(bool approved) => _answer.TrySetResult(approved);

		public async ValueTask<SshApproval> ApproveAsync(SshApprovalRequest request, CancellationToken cancellationToken = default)
		{
			_asked.TrySetResult();

			return new SshApproval { Approved = await _answer.Task.WaitAsync(cancellationToken), Approver = "boss" };
		}
	}

	// An approver that never answers, which counts what it is asked.
	[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "The semaphore makes no wait handle.")]
	private sealed class SilentApprover : ISshApprover
	{
		private readonly SemaphoreSlim _asked = new(0);

		public Task Asked(CancellationToken cancellationToken = default) => _asked.WaitAsync(cancellationToken);

		public async ValueTask<SshApproval> ApproveAsync(SshApprovalRequest request, CancellationToken cancellationToken = default)
		{
			_ = _asked.Release();
			await Task.Delay(Timeout.Infinite, cancellationToken);

			throw new InvalidOperationException("Nobody answers.");
		}
	}

	private sealed class Noted : ISshIdleHold
	{
		private volatile bool _ended;

		public bool Ended => _ended;

		public bool Taken { get; private set; }

		public void Take() => Taken = true;

		public void Allow()
		{
		}

		public void Dispose() => _ended = true;
	}

	private sealed class Holding : ISshForwardingPolicy
	{
		public ValueTask<SshForwardingDecision> AuthorizeAsync(SshForwardingContext context, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(SshForwardingDecision.RequireApproval);
	}

	private sealed class Quiet : ISshSubsystem
	{
		public string Name => SUBSYSTEM;

		public async ValueTask RunAsync(ISshSubsystemRequest request, CancellationToken cancellationToken = default)
		{
			await using ISshChannel channel = await request.AcceptAsync(cancellationToken).ConfigureAwait(false);
			await channel.Closed.ConfigureAwait(false);
		}
	}
}
