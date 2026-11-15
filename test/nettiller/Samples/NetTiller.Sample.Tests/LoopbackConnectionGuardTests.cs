// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Sample;

/// <summary>
/// The state machine of the connection guard of the sample, driven directly the way the client drives it: which outcomes it counts, what clears the count, what keeps the devices, credentials and domains apart, and the limit of the table.
/// No client, no device and no clock: the outcome of a test is a function of the order of its calls.
/// </summary>
public sealed class LoopbackConnectionGuardTests
{
	private const string DEVICE = "device-a:22";

	private const string FINGERPRINT = "fingerprint-1";

	private const int OVERLAPPING_DEVICES = 16;

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static ConnectionAttempt Attempt(string identity = DEVICE, string? domain = null, string fingerprint = FINGERPRINT) => new()
	{
		Operation = new PolicyContext
		{
			Kind = DeviceOperationKind.SendCommand,
			Host = "device-a",
			Port = 22,
			DeviceType = SampleNames.DEVICE_TYPE,
			Identity = identity,
			CredentialDomain = domain,
		},
		Number = 1,
		MaxAttempts = 1,
		Purpose = ConnectionPurpose.Session,
		CredentialFingerprint = fingerprint,
	};

	private static ConnectionAttemptOutcome Refused() => new() { Result = ConnectionAttemptResult.Failed, FailureKind = NetTillerFailureKind.AuthenticationFailed, IsDeviceRefusal = true };

	private static ConnectionAttemptOutcome Connected() => new() { Result = ConnectionAttemptResult.Connected };

	private static async Task RefuseAsync(LoopbackConnectionGuard guard, ConnectionAttempt attempt, int times)
	{
		for (int count = 0; count < times; count++)
		{
			await guard.ObserveAsync(attempt, Refused());
		}
	}

	private static async Task<ConnectionGuardDecision> AskAsync(LoopbackConnectionGuard guard, ConnectionAttempt attempt) => await guard.EvaluateAsync(attempt, Ct);

	[Fact]
	public async Task EvaluateAsync_WithNoHistory_Allows()
	{
		LoopbackConnectionGuard guard = new();

		ConnectionGuardDecision decision = await AskAsync(guard, Attempt());

		Assert.True(decision.Allowed);
		Assert.Equal(ConnectionGuardDecision.ALLOWED_CODE, decision.ReasonCode);
	}

	[Fact]
	public async Task EvaluateAsync_BelowTheLimit_Allows()
	{
		LoopbackConnectionGuard guard = new();
		await RefuseAsync(guard, Attempt(), LoopbackConnectionGuard.MAX_REFUSALS - 1);

		ConnectionGuardDecision decision = await AskAsync(guard, Attempt());

		Assert.True(decision.Allowed);
	}

	[Fact]
	public async Task EvaluateAsync_AtTheLimit_RefusesAsLockedOut_WithTheFixedReasonCodeOnly()
	{
		LoopbackConnectionGuard guard = new();
		await RefuseAsync(guard, Attempt(), LoopbackConnectionGuard.MAX_REFUSALS);

		ConnectionGuardDecision decision = await AskAsync(guard, Attempt());

		Assert.False(decision.Allowed);
		Assert.Equal(ConnectionRefusal.LockedOut, decision.Refusal);
		Assert.Equal(LoopbackConnectionGuard.LOCKED_OUT_CODE, decision.ReasonCode);
	}

	[Fact]
	public async Task ObserveAsync_OfAConnection_ClearsTheCountOfThoseCredentials()
	{
		LoopbackConnectionGuard guard = new();
		await RefuseAsync(guard, Attempt(), LoopbackConnectionGuard.MAX_REFUSALS - 1);
		await guard.ObserveAsync(Attempt(), Connected());
		await RefuseAsync(guard, Attempt(), LoopbackConnectionGuard.MAX_REFUSALS - 1);

		ConnectionGuardDecision decision = await AskAsync(guard, Attempt());

		Assert.True(decision.Allowed);
	}

	[Fact]
	public async Task ObserveAsync_OfAFailureThatIsNotARefusalOfTheCredentials_LeavesTheCountAsItIs()
	{
		LoopbackConnectionGuard guard = new();
		ConnectionAttemptOutcome timeout = new() { Result = ConnectionAttemptResult.Failed, FailureKind = NetTillerFailureKind.ConnectTimeout };
		await RefuseAsync(guard, Attempt(), LoopbackConnectionGuard.MAX_REFUSALS - 1);
		await guard.ObserveAsync(Attempt(), timeout);
		Assert.True((await AskAsync(guard, Attempt())).Allowed);

		await RefuseAsync(guard, Attempt(), 1);

		Assert.False((await AskAsync(guard, Attempt())).Allowed);
	}

	[Theory]
	[InlineData(ConnectionAttemptResult.Cancelled)]
	[InlineData(ConnectionAttemptResult.NotAttempted)]
	public async Task ObserveAsync_OfAnAttemptThatNeverReachedTheDevice_LeavesTheCountAsItIs(ConnectionAttemptResult result)
	{
		LoopbackConnectionGuard guard = new();
		await RefuseAsync(guard, Attempt(), LoopbackConnectionGuard.MAX_REFUSALS - 1);
		await guard.ObserveAsync(Attempt(), new ConnectionAttemptOutcome { Result = result });

		await RefuseAsync(guard, Attempt(), 1);

		Assert.False((await AskAsync(guard, Attempt())).Allowed);
	}

	[Fact]
	public async Task EvaluateAsync_WithOtherCredentials_Allows_AndAConnectionWithThemKeepsTheLockOfTheFirst()
	{
		LoopbackConnectionGuard guard = new();
		await RefuseAsync(guard, Attempt(), LoopbackConnectionGuard.MAX_REFUSALS);
		ConnectionAttempt rotated = Attempt(fingerprint: "fingerprint-2");

		Assert.True((await AskAsync(guard, rotated)).Allowed);
		await guard.ObserveAsync(rotated, Connected());

		Assert.True((await AskAsync(guard, rotated)).Allowed);
		Assert.False((await AskAsync(guard, Attempt())).Allowed);
	}

	[Fact]
	public async Task EvaluateAsync_ForAnotherDeviceOrAnotherCredentialDomain_Allows()
	{
		LoopbackConnectionGuard guard = new();
		await RefuseAsync(guard, Attempt(), LoopbackConnectionGuard.MAX_REFUSALS);

		Assert.True((await AskAsync(guard, Attempt(identity: "device-b:22"))).Allowed);
		Assert.True((await AskAsync(guard, Attempt(domain: "lab"))).Allowed);
		Assert.False((await AskAsync(guard, Attempt())).Allowed);
	}

	[Fact]
	public async Task Reset_ForgetsEveryCredentialOfTheDeviceInTheDomain_AndNothingElse()
	{
		LoopbackConnectionGuard guard = new();
		ConnectionAttempt second = Attempt(fingerprint: "fingerprint-2");
		ConnectionAttempt lab = Attempt(domain: "lab");
		ConnectionAttempt other = Attempt(identity: "device-b:22");
		ConnectionAttempt[] attempts = [Attempt(), second, lab, other];
		foreach (ConnectionAttempt attempt in attempts)
		{
			await RefuseAsync(guard, attempt, LoopbackConnectionGuard.MAX_REFUSALS);
		}

		guard.Reset(DEVICE);

		Assert.True((await AskAsync(guard, Attempt())).Allowed);
		Assert.True((await AskAsync(guard, second)).Allowed);
		Assert.False((await AskAsync(guard, lab)).Allowed);
		Assert.False((await AskAsync(guard, other)).Allowed);

		guard.Reset(DEVICE, "lab");

		Assert.True((await AskAsync(guard, lab)).Allowed);
	}

	[Fact]
	public async Task ObserveAsync_ForADeviceBeyondTheTable_DoesNotCountIt_AndKeepsTheDevicesInTheTable()
	{
		LoopbackConnectionGuard guard = new();
		for (int device = 0; device < LoopbackConnectionGuard.MAX_TRACKED_ENTRIES; device++)
		{
			await RefuseAsync(guard, Attempt(identity: $"tracked-{device}:22"), 1);
		}

		await RefuseAsync(guard, Attempt(identity: "overflow:22"), LoopbackConnectionGuard.MAX_REFUSALS + 1);
		await RefuseAsync(guard, Attempt(identity: "tracked-0:22"), LoopbackConnectionGuard.MAX_REFUSALS - 1);

		Assert.True((await AskAsync(guard, Attempt(identity: "overflow:22"))).Allowed);
		Assert.False((await AskAsync(guard, Attempt(identity: "tracked-0:22"))).Allowed);
	}

	[Fact]
	public async Task ObserveAsync_OfAConnection_FreesARoomInTheTable()
	{
		LoopbackConnectionGuard guard = new();
		for (int device = 0; device < LoopbackConnectionGuard.MAX_TRACKED_ENTRIES; device++)
		{
			await RefuseAsync(guard, Attempt(identity: $"tracked-{device}:22"), 1);
		}

		await guard.ObserveAsync(Attempt(identity: "tracked-0:22"), Connected());
		await RefuseAsync(guard, Attempt(identity: "newcomer:22"), LoopbackConnectionGuard.MAX_REFUSALS);

		Assert.False((await AskAsync(guard, Attempt(identity: "newcomer:22"))).Allowed);
	}

	/// <summary>
	/// Verifies that observations that overlap lose none and add none: for each of several devices, as many refusals as the limit allows are observed together and lock the device out (the count is capped at the limit, so all of
	/// them must be counted), and one refusal fewer leaves another device allowed. A start gate releases every task together, so the observations overlap whatever the scheduler does.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact(Timeout = 30_000)]
	public async Task ObserveAsync_FromManyThreadsAtOnce_CountsEveryRefusalAndNoMore()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		LoopbackConnectionGuard guard = new();
		TaskCompletionSource start = new(TaskCreationOptions.RunContinuationsAsynchronously);
		string[] atTheLimit = [.. Enumerable.Range(0, OVERLAPPING_DEVICES).Select(static number => $"at-the-limit-{number}:22")];
		string[] belowTheLimit = [.. Enumerable.Range(0, OVERLAPPING_DEVICES).Select(static number => $"below-the-limit-{number}:22")];
		Task[] observers =
		[
			.. atTheLimit.SelectMany(identity => ObservationsOf(guard, identity, LoopbackConnectionGuard.MAX_REFUSALS, start, cancellationToken)),
			.. belowTheLimit.SelectMany(identity => ObservationsOf(guard, identity, LoopbackConnectionGuard.MAX_REFUSALS - 1, start, cancellationToken)),
		];

		start.SetResult();
		await Task.WhenAll(observers).WaitAsync(cancellationToken);

		foreach (string identity in atTheLimit)
		{
			Assert.False((await AskAsync(guard, Attempt(identity))).Allowed, identity);
		}

		foreach (string identity in belowTheLimit)
		{
			Assert.True((await AskAsync(guard, Attempt(identity))).Allowed, identity);
		}
	}

	// The tasks of one device: each waits for the start gate and then observes one refusal.
	private static IEnumerable<Task> ObservationsOf(LoopbackConnectionGuard guard, string identity, int refusals, TaskCompletionSource start, CancellationToken cancellationToken) =>
		Enumerable.Range(0, refusals).Select(async _ =>
		{
			await start.Task.WaitAsync(cancellationToken);
			await guard.ObserveAsync(Attempt(identity), Refused());
		});

	[Fact]
	public async Task TheMembers_WithNullArguments_Throw()
	{
		LoopbackConnectionGuard guard = new();

		_ = await Assert.ThrowsAsync<ArgumentNullException>(async () => await guard.EvaluateAsync(null!, Ct));
		_ = await Assert.ThrowsAsync<ArgumentNullException>(async () => await guard.ObserveAsync(null!, Connected()));
		_ = await Assert.ThrowsAsync<ArgumentNullException>(async () => await guard.ObserveAsync(Attempt(), null!));
		_ = Assert.Throws<ArgumentNullException>(() => guard.Reset(null!));
	}

	[Fact]
	public void LockedOutCode_IsAValidReasonCode() =>
		Assert.Equal(LoopbackConnectionGuard.LOCKED_OUT_CODE, ConnectionGuardDecision.Deny(LoopbackConnectionGuard.LOCKED_OUT_CODE, ConnectionRefusal.LockedOut).ReasonCode);
}
