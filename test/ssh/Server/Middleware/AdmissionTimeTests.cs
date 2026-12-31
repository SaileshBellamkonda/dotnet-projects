// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

// Specification: none (GoldBull design).

using GoldBull.Ssh.Server.Doubles;
using GoldBull.Ssh.Server.Features;

namespace GoldBull.Ssh.Server.Middleware;

/// <summary>What the address policies take between two carrier layers is not taken from the time of the layers.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AdmissionTimeTests : IDisposable
{
	// The default handshake timeout is 30 seconds, which the policies have for themselves as well.
	private static readonly TimeSpan _firstLayer = TimeSpan.FromSeconds(20);
	private static readonly TimeSpan _policy = TimeSpan.FromSeconds(20);
	private static readonly TimeSpan _layerTimeLeft = TimeSpan.FromSeconds(10);

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly ManualTimeProvider _time = new();
	private readonly RecordingLoggerFactory _log = new();

	public AdmissionTimeTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	public void Dispose()
	{
		_timeout.Dispose();
		_log.Dispose();
	}

	[Fact]
	[Trait("Case", "TC-MWFIX-011")]
	public async Task SlowAdmissionBetweenLayers_LeavesTheNextLayerItsTime()
	{
		HeldLayer first = new(namesTheClient: true);
		HeldLayer second = new(namesTheClient: false);
		HeldPolicy policy = new();
		await using ServerHost host = await StartAsync(first, policy, second, Token);

		Task<ClientPeer> login = ClientPeer.LoginAsync(host.Listener.Connect(), Token);
		await HoldAsync(first, policy, Token);
		await second.Entered.WaitAsync(Token);
		second.Release();

		await using ClientPeer client = await login;
		Assert.Single(host.Connections.List());
		Assert.DoesNotContain(_log.Entries, static entry => entry.Message.Contains("Layer", StringComparison.Ordinal));
	}

	[Fact]
	[Trait("Case", "TC-MWFIX-012")]
	public async Task LayersStayBoundedAfterASlowAdmission()
	{
		HeldLayer first = new(namesTheClient: true);
		HeldLayer second = new(namesTheClient: false);
		HeldPolicy policy = new();
		await using ServerHost host = await StartAsync(first, policy, second, Token);

		await using InMemoryCarrier carrier = host.Listener.Connect();
		Task<int> closed = carrier.Stream.ReadAsync(new byte[1], Token).AsTask();
		await HoldAsync(first, policy, Token);
		await second.Entered.WaitAsync(Token);
		_time.Advance(_layerTimeLeft - TimeSpan.FromTicks(1));
		Assert.False(second.Cancelled.IsCompleted);
		_time.Advance(TimeSpan.FromTicks(1));

		await second.Cancelled.WaitAsync(Token);
		Assert.Equal(0, await closed);
	}

	// The first layer takes its time, then the policy answers after the time of the layers would have been up.
	private async Task HoldAsync(HeldLayer first, HeldPolicy policy, CancellationToken cancellationToken = default)
	{
		await first.Entered.WaitAsync(cancellationToken);
		_time.Advance(_firstLayer);
		first.Release();
		await policy.Entered.WaitAsync(cancellationToken);
		_time.Advance(_policy);
		policy.Release();
	}

	private Task<ServerHost> StartAsync(HeldLayer first, HeldPolicy policy, HeldLayer second, CancellationToken cancellationToken = default) => ServerHost.StartAsync(
		cancellationToken,
		builder =>
		{
			builder.ConfigureTransport(transport =>
			{
				transport.AddCarrierLayer(ServerHost.OWNER, "first", first);
				transport.AddCarrierLayer(ServerHost.OWNER, "second", second);
			});
			builder.AddAddressPolicy(ServerHost.OWNER, "held", policy);
		},
		_time,
		_log);

	// The first of the two names the client, so the policies judge between them.
	private sealed class HeldLayer(bool namesTheClient) : ISshCarrierLayer
	{
		private readonly TaskCompletionSource _entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
		private readonly TaskCompletionSource _released = new(TaskCreationOptions.RunContinuationsAsynchronously);
		private readonly TaskCompletionSource _cancelled = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public Task Entered => _entered.Task;

		public Task Cancelled => _cancelled.Task;

		public bool ReplacesRemoteEndPoint => namesTheClient;

		public void Release() => _released.TrySetResult();

		public async ValueTask<ISshCarrier> AcceptAsync(ISshCarrier inner, CancellationToken cancellationToken = default)
		{
			// Registered before anyone hears of the layer, so a token that is cancelled already shows at once. It is not
			// taken back, since the wait below can end this method before the callback has run.
			_ = cancellationToken.Register(() => _cancelled.TrySetResult());
			_entered.TrySetResult();

			try
			{
				await _released.Task.WaitAsync(cancellationToken);
			}
			catch (OperationCanceledException)
			{
				await inner.DisposeAsync();

				throw;
			}

			return inner;
		}
	}

	private sealed class HeldPolicy : ISshAddressPolicy
	{
		private readonly TaskCompletionSource _entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
		private readonly TaskCompletionSource _released = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public Task Entered => _entered.Task;

		public void Release() => _released.TrySetResult();

		public async ValueTask<SshAuthorizationDecision> AuthorizeAsync(EndPoint? remoteEndPoint, CancellationToken cancellationToken = default)
		{
			_entered.TrySetResult();
			await _released.Task.WaitAsync(cancellationToken);

			return SshAuthorizationDecision.Allow;
		}
	}
}
