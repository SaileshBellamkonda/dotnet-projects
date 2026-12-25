// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Sockets;
using System.Text;

using GoldBull.Ssh.Protocol.Transport;
using GoldBull.Ssh.Server.Authorization;
using GoldBull.Ssh.Server.Defence;
using GoldBull.Ssh.Server.Doubles;
using GoldBull.Ssh.Server.Features;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Server.Hosting;

/// <summary>Address policies and attempt guards of the application, asked before any key exchange.</summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AdmissionTests : IDisposable
{
	private const string REFUSED = "192.0.2.40";
	private const string OTHER = "192.0.2.41";

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public AdmissionTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(20));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	[Theory]
	[InlineData(SshAuthorizationDecision.Deny)]
	[InlineData(SshAuthorizationDecision.RequireApproval)]
	[InlineData(null)]
	[Trait("Case", "TC-SERVER-006")]
	public async Task AddressPolicy_ThatDoesNotLetAnAddressIn_RefusesBeforeKeyExchange(SshAuthorizationDecision? decision)
	{
		AddressDouble policy = new(decision);
		await using ServerHost host = await ServerHost.StartAsync(Token, builder => builder.AddAddressPolicy(ServerHost.OWNER, "one", policy));

		await AssertRefusedAsync(host, REFUSED);
		await using ClientPeer other = await ClientPeer.LoginAsync(host.Listener.Connect(From(OTHER)), Token);
	}

	[Fact]
	[Trait("Case", "TC-SERVER-006")]
	public async Task AddressPolicy_ThatAllows_CannotReopenADeniedNetwork()
	{
		await using ServerHost host = await ServerHost.StartAsync(Token, builder =>
		{
			builder.AddAddressPolicy(ServerHost.OWNER, "open", new AddressDouble(SshAuthorizationDecision.Allow));
			builder.UpdateDefenceOptions(ServerHost.OWNER, static defence => defence.DeniedNetworks.Add(REFUSED + "/32"));
		});

		await AssertRefusedAsync(host, REFUSED);
	}

	[Fact]
	[Trait("Case", "TC-SERVER-006")]
	public async Task AddressPolicy_FromAFactory_IsAskedAndARemovedOneIsNot()
	{
		AddressDouble removed = new(SshAuthorizationDecision.Deny);
		await using ServerHost host = await ServerHost.StartAsync(Token, builder =>
		{
			builder.AddAddressPolicy(ServerHost.OWNER, "removed", removed);
			builder.RemoveAddressPolicy(ServerHost.OWNER, "removed");
			builder.AddAddressPolicy(ServerHost.OWNER, "made", static _ => new AddressDouble(SshAuthorizationDecision.Deny));
		});

		await AssertRefusedAsync(host, REFUSED);
		await using ClientPeer other = await ClientPeer.LoginAsync(host.Listener.Connect(From(OTHER)), Token);
		Assert.Empty(removed.Asked);
	}

	[Fact]
	[Trait("Case", "TC-SERVER-021")]
	public async Task AttemptGuard_Selected_IsAskedAtAcceptAndAroundEachAttempt()
	{
		GuardDouble guard = new();
		await using ServerHost host = await ServerHost.StartAsync(Token, builder => builder.UseAttemptGuard(ServerHost.OWNER, guard));

		await using ClientPeer client = await ClientPeer.HandshakeAsync(host.Listener.Connect(From(OTHER)), Token);
		Assert.False(await client.TryPasswordAsync(ClientPeer.USER, "wrong", Token));

		Assert.Collection(
			guard.Checked,
			static accept => Assert.Equal((From(OTHER), null, null), (accept.RemoteEndPoint, accept.UserName, accept.Method)),
			static attempt => Assert.Equal((ClientPeer.USER, "password"), (attempt.UserName, attempt.Method)));
		Assert.Equal(SshServerAuthenticationDecision.Rejected, Assert.Single(guard.Recorded));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-SERVER-021")]
	public async Task AttemptGuard_ThatRefusesOrFailsAtAccept_RefusesBeforeKeyExchange(bool fails)
	{
		GuardDouble guard = new() { Refused = REFUSED, Fails = fails };
		await using ServerHost host = await ServerHost.StartAsync(Token, builder => builder.UseAttemptGuard(ServerHost.OWNER, "made", _ => guard));

		await AssertRefusedAsync(host, REFUSED);
		Assert.Empty(guard.Recorded);
	}

	[Fact]
	[Trait("Case", "TC-SERVER-021")]
	public async Task Admission_ThatNeverAnswers_IsGivenUpAtTheHandshakeTimeout()
	{
		ManualTimeProvider time = new();
		StalledAddressPolicy stalled = new();
		await using ServerHost host = await ServerHost.StartAsync(
			Token,
			builder => builder.AddAddressPolicy(ServerHost.OWNER, "stalled", stalled),
			time);
		await using InMemoryCarrier held = host.Listener.Connect(From(OTHER));
		Task<string> dropped = Waiting.UntilDroppedAsync(held, Token);
		await stalled.Asked.Task.WaitAsync(Token);

		await Waiting.AdvanceUntilAsync(time, dropped, TimeSpan.FromSeconds(10), Token);

		Refusal.AssertNoKeyExchange(await dropped);
		await stalled.Cancelled.Task.WaitAsync(Token);
		await held.DisposeAsync();
		await Waiting.UntilAsync(() => host.Connections.List().Count == 0, Token);
	}

	[Fact]
	[Trait("Case", "TC-SERVER-005")]
	public async Task RefusedConnections_ThatStayOpen_AreKeptOnlyUpToTheUnauthenticatedLimit()
	{
		ManualTimeProvider time = new();
		await using ServerHost host = await ServerHost.StartAsync(
			Token,
			builder => builder.UpdateDefenceOptions(ServerHost.OWNER, static defence =>
			{
				defence.MaximumUnauthenticatedConnections = 1;
				defence.DeniedNetworks.Add(REFUSED + "/32");
			}),
			time);
		await using InMemoryCarrier first = host.Listener.Connect(From(REFUSED));
		Refusal.AssertRefused(await Waiting.UntilDroppedAsync(first, Token), SshDisconnectReason.HostNotAllowedToConnect);

		// The first is still open on its side, so the second gets nothing.
		await using InMemoryCarrier second = host.Listener.Connect(From(REFUSED));
		Assert.Equal(string.Empty, await Waiting.UntilDroppedAsync(second, Token));

		await first.DisposeAsync();
		string answer = string.Empty;

		while (answer.Length == 0)
		{
			await using InMemoryCarrier next = host.Listener.Connect(From(REFUSED));
			answer = await Waiting.UntilDroppedAsync(next, Token);
		}

		Refusal.AssertRefused(answer, SshDisconnectReason.HostNotAllowedToConnect);
	}

	// A client acts on its success at once, so by then the list names its user and its place is free again. The log
	// holds the connection where the server reports the login, so that nothing done after it can be in time.
	[Fact]
	[Trait("Case", "TC-SERVER-005")]
	public async Task Login_IsRecordedAndItsPlaceFreeBeforeTheClientHearsOfSuccess()
	{
		using HeldLog log = new(18214);
		await using ServerHost host = await ServerHost.StartAsync(
			Token,
			builder =>
			{
				builder.Services.AddSingleton<ILoggerFactory>(log);
				builder.UpdateDefenceOptions(ServerHost.OWNER, static defence => defence.MaximumUnauthenticatedPerSource = 1);
			});

		await using ClientPeer first = await ClientPeer.LoginAsync(host.Listener.Connect(From("192.0.2.1")), Token);
		Assert.Equal(ClientPeer.USER, Assert.Single(host.Connections.List()).User?.UserName);
		await using ClientPeer second = await ClientPeer.LoginAsync(host.Listener.Connect(From("192.0.2.1")), Token);
		log.Release();
	}

	// Over a real socket, with what the client has sent still unread when the refusal starts.
	[Fact]
	[Trait("Case", "TC-SERVER-006")]
	public async Task Refusal_OverTcpToAClientThatHasSentData_ReachesIt()
	{
		SshServerListenOptions options = new() { Port = 0 };
		options.Addresses.Add("127.0.0.1");
		await using ISshServerListener listener = await new SshTcpServerListenerFactory(options).ListenAsync(Token);
		using TcpClient client = new(AddressFamily.InterNetwork);
		await client.ConnectAsync(Assert.IsType<IPEndPoint>(listener.LocalEndPoint), Token);
		await using NetworkStream sent = client.GetStream();
		await sent.WriteAsync(new byte[8192], Token);
		client.Client.Shutdown(SocketShutdown.Send);
		ISshCarrier carrier = await listener.AcceptAsync(Token);
		await using ServiceProvider provider = new ServiceCollection().AddSsh().Services.BuildServiceProvider();
		SshServerTransportOptions transport = new() { Registry = provider.GetRequiredService<ISshRegistry>(), HostKeys = [] };

		await SshTransport.RefuseAsync(carrier, transport, SshDisconnectReason.HostNotAllowedToConnect, cancellationToken: Token);
		using MemoryStream received = new();
		await sent.CopyToAsync(received, Token);

		Refusal.AssertRefused(Encoding.Latin1.GetString(received.ToArray()), SshDisconnectReason.HostNotAllowedToConnect);
	}

	private static IPEndPoint From(string address) => new(IPAddress.Parse(address), 50000);

	private async Task AssertRefusedAsync(ServerHost host, string address)
	{
		await using InMemoryCarrier refused = host.Listener.Connect(From(address));
		Refusal.AssertRefused(await Waiting.UntilDroppedAsync(refused, Token), SshDisconnectReason.HostNotAllowedToConnect);
	}

	/// <summary>Decides as it is told about one address and abstains about the others; fails when told nothing.</summary>
	private sealed class AddressDouble(SshAuthorizationDecision? decision) : ISshAddressPolicy
	{
		public ConcurrentQueue<EndPoint?> Asked { get; } = new();

		public ValueTask<SshAuthorizationDecision> AuthorizeAsync(EndPoint? remoteEndPoint, CancellationToken cancellationToken = default)
		{
			Asked.Enqueue(remoteEndPoint);

			return !From(REFUSED).Equals(remoteEndPoint) ? ValueTask.FromResult(SshAuthorizationDecision.Abstain)
				: decision is SshAuthorizationDecision answer ? ValueTask.FromResult(answer)
				: throw new InvalidOperationException("The policy store is away.");
		}
	}

	/// <summary>Answers only when its token is cancelled.</summary>
	private sealed class StalledAddressPolicy : ISshAddressPolicy
	{
		public TaskCompletionSource Asked { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public TaskCompletionSource Cancelled { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public async ValueTask<SshAuthorizationDecision> AuthorizeAsync(EndPoint? remoteEndPoint, CancellationToken cancellationToken = default)
		{
			using CancellationTokenRegistration registration = cancellationToken.Register(Cancelled.SetResult);
			Asked.SetResult();
			await Cancelled.Task;

			return SshAuthorizationDecision.Allow;
		}
	}

	/// <summary>A log that does not come back from one event until it is released, or after ten seconds.</summary>
	private sealed class HeldLog(int held) : ILoggerFactory, ILogger
	{
		private readonly ManualResetEventSlim _released = new();

		public void Release() => _released.Set();

		public ILogger CreateLogger(string categoryName) => this;

		public void AddProvider(ILoggerProvider provider)
		{
		}

		public IDisposable? BeginScope<TState>(TState state)
			where TState : notnull => null;

		public bool IsEnabled(LogLevel logLevel) => true;

		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
		{
			if (eventId.Id == held)
			{
				_ = _released.Wait(TimeSpan.FromSeconds(10));
			}
		}

		// The host, declared after this, is gone by now, so nothing waits any more.
		public void Dispose() => _released.Dispose();
	}

	private sealed class GuardDouble : ISshAttemptGuard
	{
		public string? Refused { get; init; }

		public bool Fails { get; init; }

		public ConcurrentQueue<SshAuthenticationAttempt> Checked { get; } = new();

		public ConcurrentQueue<SshServerAuthenticationDecision> Recorded { get; } = new();

		public ValueTask<SshAttemptVerdict> CheckAsync(SshAuthenticationAttempt attempt, CancellationToken cancellationToken = default)
		{
			Checked.Enqueue(attempt);
			bool refused = Refused is not null && From(Refused).Equals(attempt.RemoteEndPoint);

			return refused && Fails
				? throw new InvalidOperationException("The guard store is away.")
				: ValueTask.FromResult(new SshAttemptVerdict(!refused, TimeSpan.Zero));
		}

		public ValueTask RecordAsync(SshAuthenticationAttempt attempt, SshServerAuthenticationDecision outcome, CancellationToken cancellationToken = default)
		{
			Recorded.Enqueue(outcome);

			return ValueTask.CompletedTask;
		}
	}
}
