// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Client.Doubles;
using GoldBull.Ssh.TestKit.Time;

namespace GoldBull.Ssh.Client.Pooling;

public sealed partial class PoolTests
{
	// A revoked certificate is reported as rejected by the X.509 verifier, so both end the connection.
	[Theory]
	[InlineData(SshHostKeyDecision.Revoked)]
	[InlineData(SshHostKeyDecision.Rejected)]
	[Trait("Case", "TC-CLIENT-038")]
	public async Task KeptConnection_WhoseKeyIsRefusedNow_IsDisconnectedAndNotHandedOut(SshHostKeyDecision decision)
	{
		SwitchableVerifier verifier = new();
		await using ServingServer server = new();
		await using TestClient client = PoolClient.Create(server);
		SshConnectionIdentity identity = Verified(verifier);
		ISshConnection kept = await RentAndReturnAsync(client, identity);
		SshConnection served = await server.ConnectionAsync(0, Token);
		verifier.Decides(decision);

		SshHostKeyException refused = await Assert.ThrowsAsync<SshHostKeyException>(
			() => client.Pool.RentAsync(identity, Token).AsTask());

		Assert.Equal(decision, refused.Decision);
		await kept.Closed.WaitAsync(Token);
		await served.Closed.WaitAsync(Token);
		Assert.Equal(SshDisconnectReason.HostKeyNotVerifiable, served.Disconnection?.Reason);
		Assert.Equal(2, server.Connector.Attempts);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-CLIENT-038")]
	public async Task RevokedConnection_IsReplacedByOneThatIsVerifiedAnew(bool channel)
	{
		SwitchableVerifier verifier = new();
		ProgramDouble program = new();
		await using ServingServer server = new(program.Configure);
		await using TestClient client = PoolClient.Create(server);
		SshConnectionIdentity identity = Verified(verifier);
		ISshConnection kept = await RentAndReturnAsync(client, identity);
		Queue<SshHostKeyDecision> answers = new([SshHostKeyDecision.Revoked, SshHostKeyDecision.Trusted]);
		verifier.Answer = () => ValueTask.FromResult(answers.Dequeue());

		if (channel)
		{
			await using ISshChannel opened = await client.Pool.OpenChannelAsync(identity, SshChannelTypes.SESSION, cancellationToken: Token);
		}
		else
		{
			Assert.NotSame(kept, await RentAndReturnAsync(client, identity));
		}

		await kept.Closed.WaitAsync(Token);
		Assert.Empty(answers);
		Assert.Equal(2, server.Connector.Attempts);
	}

	// An unknown key was accepted by the policy and a changed one is no revocation: neither ends a kept connection.
	[Theory]
	[InlineData(SshHostKeyDecision.Trusted, SshHostKeyDecision.Trusted)]
	[InlineData(SshHostKeyDecision.Unknown, SshHostKeyDecision.Unknown)]
	[InlineData(SshHostKeyDecision.Trusted, SshHostKeyDecision.Changed)]
	[Trait("Case", "TC-CLIENT-038")]
	public async Task KeptConnection_WhoseKeyIsNotRevoked_IsReusedWithoutAskingThePolicy(SshHostKeyDecision first, SshHostKeyDecision later)
	{
		SwitchableVerifier verifier = new();
		verifier.Decides(first);
		AcceptingUnknownKeys unknownKeys = new();
		await using ServingServer server = new();
		await using TestClient client = PoolClient.Create(server);
		SshConnectionIdentity identity = Verified(verifier, unknownKeys);
		ISshConnection kept = await RentAndReturnAsync(client, identity);
		int policyCalls = unknownKeys.Calls;
		verifier.Decides(later);

		ISshConnection again = await RentAndReturnAsync(client, identity);

		Assert.Same(kept, again);
		Assert.Equal(policyCalls, unknownKeys.Calls);
		Assert.Equal(1, server.Connector.Attempts);
		SshHostKeyContext[] asked = [.. verifier.Asked];
		Assert.Equal(2, asked.Length);
		Assert.True(asked[1].IsReExchange);
		Assert.Equal(asked[0].HostName, asked[1].HostName);
		Assert.Equal(asked[0].Port, asked[1].Port);
		Assert.Equal(asked[0].Algorithm, asked[1].Algorithm);
		Assert.Equal(asked[0].HostKey.Blob.ToArray(), asked[1].HostKey.Blob.ToArray());
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-CLIENT-038")]
	public async Task FailingLookup_HandsNothingOut_AndKeepsTheConnection(bool channel)
	{
		SwitchableVerifier verifier = new();
		ProgramDouble program = new();
		await using ServingServer server = new(program.Configure);
		await using TestClient client = PoolClient.Create(server, OneLeaseAtMost);
		SshConnectionIdentity identity = Verified(verifier);
		ISshConnection kept = await RentAndReturnAsync(client, identity);
		verifier.Answer = static () => throw new IOException("The store cannot be read.");

		SshException failure = await Assert.ThrowsAsync<SshException>(() => channel
			? client.Pool.OpenChannelAsync(identity, SshChannelTypes.SESSION, cancellationToken: Token).AsTask()
			: client.Pool.RentAsync(identity, Token).AsTask());

		Assert.IsType<IOException>(failure.InnerException);
		Assert.Equal(SshDisconnectReason.HostKeyNotVerifiable, failure.DisconnectReason);
		Assert.False(kept.Closed.IsCompleted);
		verifier.Decides(SshHostKeyDecision.Trusted);
		Assert.Same(kept, await RentAndReturnAsync(client, identity));
		Assert.Equal(1, server.Connector.Attempts);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-CLIENT-038")]
	public async Task LookupWithoutAnAnswer_EndsWithTheCallerOrTheTimeLimit(bool cancel)
	{
		ManualTimeProvider time = new();
		SwitchableVerifier verifier = new();
		await using ServingServer server = new();
		await using TestClient client = PoolClient.Create(server, OneLeaseAtMost, time);
		SshConnectionIdentity identity = Verified(verifier);
		ISshConnection kept = await RentAndReturnAsync(client, identity);
		TaskCompletionSource<SshHostKeyDecision> never = new();
		verifier.Answer = () => new ValueTask<SshHostKeyDecision>(never.Task);
		using CancellationTokenSource caller = CancellationTokenSource.CreateLinkedTokenSource(Token);
		Task<ISshConnectionLease> waiting = client.Pool.RentAsync(identity, caller.Token).AsTask();

		if (cancel)
		{
			await caller.CancelAsync();
			await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting.WaitAsync(Token));
		}
		else
		{
			time.Advance(new SshLimits().HandshakeTimeout);
			SshException failure = await Assert.ThrowsAsync<SshException>(() => waiting.WaitAsync(Token));
			Assert.IsType<TimeoutException>(failure.InnerException);
		}

		verifier.Decides(SshHostKeyDecision.Trusted);
		Assert.Same(kept, await RentAndReturnAsync(client, identity));
	}

	[Fact]
	[Trait("Case", "TC-CLIENT-038")]
	public async Task HeldLease_IsDisconnected_WhenTheKeyIsFoundRevoked()
	{
		SwitchableVerifier verifier = new();
		ProgramDouble program = new();
		await using ServingServer server = new(program.Configure);
		await using TestClient client = PoolClient.Create(server);
		SshConnectionIdentity identity = Verified(verifier);
		await using ISshConnectionLease held = await client.Pool.RentAsync(identity, Token);
		ISshConnection connection = held.Connection;
		ISshChannel running = await connection.OpenChannelAsync(SshChannelTypes.SESSION, cancellationToken: Token);
		verifier.Decides(SshHostKeyDecision.Revoked);

		await Assert.ThrowsAsync<SshHostKeyException>(() => client.Pool.RentAsync(identity, Token).AsTask());

		await connection.Closed.WaitAsync(Token);
		await running.Closed.WaitAsync(Token);
	}

	// One caller's lookup is still under way when another's finds the key revoked.
	[Fact]
	[Trait("Case", "TC-CLIENT-038")]
	public async Task ConnectionDroppedDuringALookup_IsNotHandedOut()
	{
		SwitchableVerifier verifier = new();
		await using ServingServer server = new();
		await using TestClient client = PoolClient.Create(server);
		SshConnectionIdentity identity = Verified(verifier);
		ISshConnection kept = await RentAndReturnAsync(client, identity);
		TaskCompletionSource<SshHostKeyDecision> slow = new(TaskCreationOptions.RunContinuationsAsynchronously);
		verifier.Answer = () => new ValueTask<SshHostKeyDecision>(slow.Task);
		Task<ISshConnection> first = RentAndReturnAsync(client, identity);
		Queue<SshHostKeyDecision> answers = new([SshHostKeyDecision.Revoked]);
		verifier.Answer = () => ValueTask.FromResult(answers.Count > 0 ? answers.Dequeue() : SshHostKeyDecision.Trusted);

		ISshConnection second = await RentAndReturnAsync(client, identity);
		slow.SetResult(SshHostKeyDecision.Trusted);

		Assert.NotSame(kept, second);
		Assert.NotSame(kept, await first);
	}

	[Fact]
	[Trait("Case", "TC-CLIENT-038")]
	public async Task ConnectionJustMade_IsNotLookedUpAgain()
	{
		SwitchableVerifier verifier = new();
		TaskCompletionSource<SshHostKeyDecision> atConnect = new(TaskCreationOptions.RunContinuationsAsynchronously);
		verifier.Answer = () => new ValueTask<SshHostKeyDecision>(atConnect.Task);
		await using ServingServer server = new();
		await using TestClient client = PoolClient.Create(server);
		SshConnectionIdentity identity = Verified(verifier);
		Task<ISshConnection> first = RentAndReturnAsync(client, identity);
		Task<ISshConnection> second = RentAndReturnAsync(client, identity);

		atConnect.SetResult(SshHostKeyDecision.Trusted);

		Assert.Same(await first, await second);
		Assert.Single(verifier.Asked);
	}

	private static SshConnectionIdentity Verified(ISshHostKeyVerifier verifier, ISshUnknownHostKeyPolicy? unknownKeys = null) =>
		PoolClient.Identity() with { HostTrust = new SshHostTrust { Verifier = verifier, UnknownKeys = unknownKeys ?? new AcceptingUnknownKeys() } };

	private static void OneLeaseAtMost(ISshClientBuilder builder) => builder.UpdatePoolOptions(TestClient.OWNER, static options =>
	{
		options.MaximumConnections = 1;
		options.MaximumLeasesPerConnection = 1;
		options.RentTimeout = TimeSpan.FromSeconds(5);
	});
}
