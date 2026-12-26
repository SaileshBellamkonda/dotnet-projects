// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

using GoldBull.Ssh.Protocol.Negotiation;
using GoldBull.Ssh.Protocol.Packets;
using GoldBull.Ssh.Server.Authentication;
using GoldBull.Ssh.Server.Authority;
using GoldBull.Ssh.Server.Doubles;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Server.Separation;

/// <summary>The authority runs one key exchange at a time, in state, and keeps nothing that arrives too late.</summary>
/// <remarks>
/// <para>
/// Specification: RFC 4253 sections 7.1, 7.2 and 9.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AuthorityGuardTests : IAsyncDisposable
{
	private const string METHOD = "held@goldbull.test";

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly ServiceProvider _provider;
	private readonly SshEcdsaPrivateKey _hostKey;
	private readonly HeldMethod _method;
	private readonly SshInProcessAuthority _authority;

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The host key owns the key it is given.")]
	public AuthorityGuardTests()
	{
		_timeout.CancelAfter(TimeSpan.FromSeconds(30));
		ServiceCollection services = new();
		services.AddSsh();
		_provider = services.BuildServiceProvider();
		_hostKey = new SshEcdsaPrivateKey(ECDsa.Create(ECCurve.NamedCurves.nistP256));
		ISshRegistry registry = _provider.GetRequiredService<ISshRegistry>();
		_method = new HeldMethod(registry.KeyExchanges[0].Hash);
		registry.KeyExchanges.Add(_method);
		_authority = new SshInProcessAuthority(
			new SshServerAuthentication(new SshServerAuthenticationSettings { Methods = [] }),
			new SshServerTransportOptions { Registry = registry, HostKeys = [_hostKey] },
			reportedRemoteEndPoint: null,
			audit: null);
	}

	private CancellationToken Token => _timeout.Token;

	public async ValueTask DisposeAsync()
	{
		_method.Release();
		_authority.Dispose();
		await _provider.DisposeAsync();
		_hostKey.Dispose();
		_timeout.Dispose();
	}

	[Fact]
	[Trait("Case", "TC-SRVAUTH-014")]
	public async Task Exchange_WhileAnotherRuns_IsRefused()
	{
		Task<SshKeyExchangeResult> first = StartExchange();
		await _method.Entered.WaitAsync(Token);
		Task<SshKeyExchangeResult> second = StartExchange();

		await Assert.ThrowsAsync<InvalidOperationException>(() => second.WaitAsync(TimeSpan.FromSeconds(5), Token));

		_method.Release();
		_ = await first;
		Assert.Equal(1, _method.Runs);
	}

	[Fact]
	[Trait("Case", "TC-SRVAUTH-015")]
	public async Task Exchange_WhileClosing_IsRefused()
	{
		_authority.Close();

		await Assert.ThrowsAsync<InvalidOperationException>(() => StartExchange().WaitAsync(TimeSpan.FromSeconds(5), Token));

		Assert.Equal(0, _method.Runs);
	}

	// The connection is gone when the method comes back: nobody else would dispose what it kept.
	[Fact]
	[Trait("Case", "TC-SRVAUTH-016")]
	public async Task StateThatArrivesAfterDisposal_IsDisposed()
	{
		Task<SshKeyExchangeResult> running = StartExchange();
		await _method.Entered.WaitAsync(Token);
		_authority.Dispose();
		_method.Release();

		await Assert.ThrowsAsync<InvalidOperationException>(() => running);
		Assert.True(_method.State.Disposed);
	}

	[Fact]
	[Trait("Case", "TC-SRVAUTH-017")]
	public async Task LaterExchange_LeavesTheSessionIdentifier()
	{
		_method.Release();
		_ = await StartExchange();
		byte[] first = _authority.SessionId.ToArray();

		SshKeyExchangeResult second = await StartExchange();

		Assert.NotEqual(first, second.ExchangeHash.ToArray());
		Assert.Equal(first, _authority.SessionId.ToArray());
	}

	private Task<SshKeyExchangeResult> StartExchange()
	{
		_ = _authority.CreateKexInit();
		ISshRegistry registry = _provider.GetRequiredService<ISshRegistry>();
		SshKeyExchangeInit client = SshKeyExchangeInit.Create(registry, new ZeroRandom()) with { KeyExchangeAlgorithms = [METHOD] };
		SshServerKeyExchangeRequest request = new()
		{
			ClientIdentification = "SSH-2.0-client"u8.ToArray(),
			ServerIdentification = "SSH-2.0-server"u8.ToArray(),
			ClientInit = client.ToPayload(),
		};

		return Task.Run(async () => await _authority.RunAsync(request, new NoChannel(), Token), Token);
	}

	private sealed class ZeroRandom : ISshRandom
	{
		public void Fill(Span<byte> buffer) => buffer.Clear();
	}

	private sealed class NoChannel : ISshKeyExchangeChannel
	{
		public ValueTask SendAsync(ReadOnlyMemory<byte> payload, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public ValueTask<ReadOnlyMemory<byte>> ReceiveAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
	}

	private sealed class KeptState : IDisposable
	{
		public bool Disposed { get; private set; }

		public void Dispose() => Disposed = true;
	}

	// A method that waits until the test lets it go, and keeps a state.
	private sealed class HeldMethod(ISshHash hash) : ISshKeyExchangeAlgorithm
	{
		private readonly TaskCompletionSource _entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
		private readonly TaskCompletionSource _released = new(TaskCreationOptions.RunContinuationsAsynchronously);
		private int _runs;

		public string Name => METHOD;

		public ISshHash Hash => hash;

		public SshSharedSecretEncoding SharedSecretEncoding => SshSharedSecretEncoding.Mpint;

		public SshServerProof ServerProof => SshServerProof.HostSignature;

		public SshHostKeyCapabilities RequiredHostKeyCapabilities => SshHostKeyCapabilities.Signature;

		public int SecurityStrength => 128;

		public IReadOnlyList<SshMessageDeclaration> Messages => [];

		public KeptState State { get; } = new();

		public Task Entered => _entered.Task;

		public int Runs => Volatile.Read(ref _runs);

		public void Release() => _released.TrySetResult();

		public ValueTask<SshKeyExchangeResult> RunClientAsync(ISshClientKeyExchangeContext context, CancellationToken cancellationToken = default) =>
			throw new NotSupportedException();

		public async ValueTask<SshKeyExchangeResult> RunServerAsync(ISshServerKeyExchangeContext context, CancellationToken cancellationToken = default)
		{
			byte run = (byte)Interlocked.Increment(ref _runs);
			_entered.TrySetResult();
			await _released.Task.WaitAsync(cancellationToken);
			byte[] exchangeHash = new byte[32];
			exchangeHash[0] = run;

			return new SshKeyExchangeResult { SharedSecret = new byte[32], ExchangeHash = exchangeHash, KeyExchangeState = State };
		}
	}
}
