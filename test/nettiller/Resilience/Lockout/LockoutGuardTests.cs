// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.NetTiller.Resilience.Lockout.LockoutGuardFixtures;

namespace GoldBull.NetTiller.Resilience.Lockout;

/// <summary>
/// Tests of the lockout guard itself, without a client: what it counts, when it starts and ends a cooldown, what clears a count, how the pairs of a device and credentials are told apart and how many of them it keeps.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class LockoutGuardTests
{
	private static readonly TimeSpan _cooldown = TimeSpan.FromMinutes(15);

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <summary>
	/// Verifies that a guard with no history for a device allows the attempt, with the reason code of an allowance.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task EvaluateAsync_WithNoHistory_Allows()
	{
		// Arrange
		DeviceLockoutGuard guard = Guard(new ManualTimeProvider());

		// Act
		ConnectionGuardDecision decision = await AskAsync(guard, Attempt(), Ct);

		// Assert
		Assert.True(decision.Allowed);
		Assert.Equal("guard.allowed", decision.ReasonCode);
		Assert.Equal(0, guard.TrackedEntries);
	}

	/// <summary>
	/// Verifies that one refusal less than the limit still allows the next attempt, and that the guard holds that count.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task EvaluateAsync_BelowTheLimit_Allows()
	{
		// Arrange
		DeviceLockoutGuard guard = Guard(new ManualTimeProvider(), maxRefusals: 3);
		await RefuseAsync(guard, Attempt(), 2);

		// Act
		ConnectionGuardDecision decision = await AskAsync(guard, Attempt(), Ct);

		// Assert
		Assert.True(decision.Allowed);
		Assert.Equal(2, guard.RefusalsOf(DEVICE, FINGERPRINT));
	}

	/// <summary>
	/// Verifies that the refusal that reaches the limit makes the guard refuse the next attempt as a lockout, with the reason code of the guard and nothing else to say, and that the guard holds the count at the limit.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task EvaluateAsync_AtTheLimit_RefusesAsLockedOut_WithTheFixedReasonCodeOnly()
	{
		// Arrange
		DeviceLockoutGuard guard = Guard(new ManualTimeProvider(), maxRefusals: 3);
		await RefuseAsync(guard, Attempt(), 3);

		// Act
		ConnectionGuardDecision decision = await AskAsync(guard, Attempt(), Ct);

		// Assert
		Assert.False(decision.Allowed);
		Assert.Equal("lockout.active", decision.ReasonCode);
		Assert.Equal(ConnectionRefusal.LockedOut, decision.Refusal);
		Assert.Equal(3, guard.RefusalsOf(DEVICE, FINGERPRINT));
	}

	/// <summary>
	/// Verifies that a limit of one refuses the attempt after the first refusal by the device.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task EvaluateAsync_WithALimitOfOne_RefusesAfterTheFirstRefusal()
	{
		// Arrange
		DeviceLockoutGuard guard = Guard(new ManualTimeProvider(), maxRefusals: 1);
		await RefuseAsync(guard, Attempt(), 1);

		// Act
		ConnectionGuardDecision decision = await AskAsync(guard, Attempt(), Ct);

		// Assert
		Assert.False(decision.Allowed);
	}

	/// <summary>
	/// Verifies that a failure that is not a refusal of the credentials by the device is never counted: a secret that could not be resolved (an authentication failure without the mark of a device refusal), a timeout of the login, a refused
	/// connection, a rejected configuration or host key, a busy device, a refusal by a guard, and a failure that has no category. A secret that a decoder could not read has no category of its own: the guard reads only the mark of a device refusal, so every
	/// row here is the same rule.
	/// </summary>
	/// <param name="failureKind">The category of the failure, or <see langword="null"/> for none.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(NetTillerFailureKind.AuthenticationFailed)]
	[InlineData(NetTillerFailureKind.ConnectTimeout)]
	[InlineData(NetTillerFailureKind.ConnectFailed)]
	[InlineData(NetTillerFailureKind.ConfigRejected)]
	[InlineData(NetTillerFailureKind.HostKeyRejected)]
	[InlineData(NetTillerFailureKind.DeviceBusy)]
	[InlineData(NetTillerFailureKind.LockoutGuard)]
	[InlineData(NetTillerFailureKind.AuthorizationDenied)]
	[InlineData(NetTillerFailureKind.ProtocolError)]
	[InlineData(null)]
	public async Task ObserveAsync_OfAFailureThatIsNotARefusalByTheDevice_IsNotCounted(NetTillerFailureKind? failureKind)
	{
		// Arrange
		DeviceLockoutGuard guard = Guard(new ManualTimeProvider(), maxRefusals: 3);
		await RefuseAsync(guard, Attempt(), 2);
		ConnectionAttemptOutcome local = new() { Result = ConnectionAttemptResult.Failed, FailureKind = failureKind, IsDeviceRefusal = false };

		// Act
		await guard.ObserveAsync(Attempt(), local);
		await guard.ObserveAsync(Attempt(), local);

		// Assert
		Assert.Equal(2, guard.RefusalsOf(DEVICE, FINGERPRINT));
		Assert.True((await AskAsync(guard, Attempt(), Ct)).Allowed);
	}

	/// <summary>
	/// Verifies that an authorization refusal by the device (not an authentication exception, so it does not say the device refused the credentials) neither counts nor clears the count of credential refusals, so permission-denied writes never lock an account.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ObserveAsync_OfAnAuthorizationRefusal_LeavesTheCountAsItIs()
	{
		// Arrange
		DeviceLockoutGuard guard = Guard(new ManualTimeProvider(), maxRefusals: 3);
		await RefuseAsync(guard, Attempt(), 2);
		ConnectionAttemptOutcome denied = new() { Result = ConnectionAttemptResult.Failed, FailureKind = NetTillerFailureKind.AuthorizationDenied, IsDeviceRefusal = false };

		// Act
		await guard.ObserveAsync(Attempt(), denied);
		await guard.ObserveAsync(Attempt(), denied);

		// Assert
		Assert.Equal(2, guard.RefusalsOf(DEVICE, FINGERPRINT));
		Assert.True((await AskAsync(guard, Attempt(), Ct)).Allowed);
	}

	/// <summary>
	/// Verifies that an attempt that was canceled and an attempt that a later guard refused leave the count as it is, and that a result that is neither a failure nor a refusal never makes an entry.
	/// </summary>
	/// <param name="result">How the attempt ended.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(ConnectionAttemptResult.Cancelled)]
	[InlineData(ConnectionAttemptResult.NotAttempted)]
	public async Task ObserveAsync_OfAnAttemptThatNeverReachedTheDevice_LeavesTheCountAsItIs(ConnectionAttemptResult result)
	{
		// Arrange
		DeviceLockoutGuard guard = Guard(new ManualTimeProvider(), maxRefusals: 3);
		await RefuseAsync(guard, Attempt(), 2);

		// Act
		await guard.ObserveAsync(Attempt(), new ConnectionAttemptOutcome { Result = result, IsDeviceRefusal = true });
		await guard.ObserveAsync(Attempt("device-b:22"), new ConnectionAttemptOutcome { Result = result, IsDeviceRefusal = true });

		// Assert
		Assert.Equal(2, guard.RefusalsOf(DEVICE, FINGERPRINT));
		Assert.Equal(0, guard.RefusalsOf("device-b:22", FINGERPRINT));
		Assert.Equal(1, guard.TrackedEntries);
	}

	/// <summary>
	/// Verifies that a connection clears the count of its pair, so the refusals that count are consecutive ones: two refusals, a connection and two more never reach a limit of three.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ObserveAsync_OfAConnection_ClearsTheCount()
	{
		// Arrange
		DeviceLockoutGuard guard = Guard(new ManualTimeProvider(), maxRefusals: 3);
		await RefuseAsync(guard, Attempt(), 2);

		// Act
		await guard.ObserveAsync(Attempt(), Connected());
		await RefuseAsync(guard, Attempt(), 2);

		// Assert
		Assert.Equal(2, guard.RefusalsOf(DEVICE, FINGERPRINT));
		Assert.True((await AskAsync(guard, Attempt(), Ct)).Allowed);
	}

	/// <summary>
	/// Verifies the end of a cooldown with literal boundaries: the guard refuses one tick before the cooldown ends and allows when it ends.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task EvaluateAsync_BeforeTheCooldownEnds_Refuses_AndWhenItEndsAllows()
	{
		// Arrange
		ManualTimeProvider clock = new();
		DeviceLockoutGuard guard = Guard(clock, maxRefusals: 3, cooldown: _cooldown);
		await RefuseAsync(guard, Attempt(), 3);

		// Act and Assert: still refused one tick before the end
		clock.Advance(TimeSpan.FromMinutes(15) - TimeSpan.FromTicks(1));
		Assert.False((await AskAsync(guard, Attempt(), Ct)).Allowed);

		// the cooldown has ended
		clock.Advance(TimeSpan.FromTicks(1));
		Assert.True((await AskAsync(guard, Attempt(), Ct)).Allowed);
	}

	/// <summary>
	/// Verifies that the count stays at the limit after the cooldown: the next attempt is allowed, and one more refusal by the device locks the pair again at once, for a whole new cooldown, with the count still at the limit and not above it.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ObserveAsync_OfOneRefusalAfterTheCooldown_LocksAgainAtOnce_ForAWholeNewCooldown()
	{
		// Arrange
		ManualTimeProvider clock = new();
		DeviceLockoutGuard guard = Guard(clock, maxRefusals: 3, cooldown: _cooldown);
		await RefuseAsync(guard, Attempt(), 3);
		clock.Advance(_cooldown);
		Assert.True((await AskAsync(guard, Attempt(), Ct)).Allowed);
		Assert.Equal(3, guard.RefusalsOf(DEVICE, FINGERPRINT));

		// Act
		await RefuseAsync(guard, Attempt(), 1);

		// Assert
		Assert.Equal(3, guard.RefusalsOf(DEVICE, FINGERPRINT));
		Assert.False((await AskAsync(guard, Attempt(), Ct)).Allowed);
		clock.Advance(TimeSpan.FromMinutes(15) - TimeSpan.FromTicks(1));
		Assert.False((await AskAsync(guard, Attempt(), Ct)).Allowed);
		clock.Advance(TimeSpan.FromTicks(1));
		Assert.True((await AskAsync(guard, Attempt(), Ct)).Allowed);
	}

	/// <summary>
	/// Verifies that a connection after a cooldown clears the count: three more refusals are needed again, two are not enough.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ObserveAsync_OfAConnectionAfterTheCooldown_ClearsTheCount_SoTheWholeLimitIsNeededAgain()
	{
		// Arrange
		ManualTimeProvider clock = new();
		DeviceLockoutGuard guard = Guard(clock, maxRefusals: 3, cooldown: _cooldown);
		await RefuseAsync(guard, Attempt(), 3);
		clock.Advance(_cooldown);

		// Act
		await guard.ObserveAsync(Attempt(), Connected());
		await RefuseAsync(guard, Attempt(), 2);

		// Assert
		Assert.Equal(2, guard.RefusalsOf(DEVICE, FINGERPRINT));
		Assert.True((await AskAsync(guard, Attempt(), Ct)).Allowed);
		await RefuseAsync(guard, Attempt(), 1);
		Assert.False((await AskAsync(guard, Attempt(), Ct)).Allowed);
	}

	/// <summary>
	/// Verifies that the cooldown has the length of the option and not a fixed one: with a cooldown of ten seconds the guard allows at ten seconds and not before.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task EvaluateAsync_UsesTheCooldownOfTheOptions()
	{
		// Arrange
		ManualTimeProvider clock = new();
		DeviceLockoutGuard guard = Guard(clock, maxRefusals: 2, cooldown: TimeSpan.FromSeconds(10));
		await RefuseAsync(guard, Attempt(), 2);

		// Act and Assert
		clock.Advance(TimeSpan.FromSeconds(9));
		Assert.False((await AskAsync(guard, Attempt(), Ct)).Allowed);
		clock.Advance(TimeSpan.FromSeconds(1));
		Assert.True((await AskAsync(guard, Attempt(), Ct)).Allowed);
	}

	/// <summary>
	/// Verifies that a refusal that arrives while the cooldown runs (an attempt that was already in flight when the limit was reached) does not extend the cooldown.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ObserveAsync_OfARefusalDuringTheCooldown_DoesNotExtendIt()
	{
		// Arrange
		ManualTimeProvider clock = new();
		DeviceLockoutGuard guard = Guard(clock, maxRefusals: 3, cooldown: _cooldown);
		await RefuseAsync(guard, Attempt(), 3);
		clock.Advance(TimeSpan.FromMinutes(10));

		// Act
		await RefuseAsync(guard, Attempt(), 2);
		clock.Advance(TimeSpan.FromMinutes(5));

		// Assert
		Assert.True((await AskAsync(guard, Attempt(), Ct)).Allowed);
		Assert.Equal(3, guard.RefusalsOf(DEVICE, FINGERPRINT));
	}

	/// <summary>
	/// Verifies that the guard keeps the count of each device apart: a device at its limit is refused while another device is allowed and has no count.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task EvaluateAsync_ForTwoDevices_JudgesEachOnItsOwn()
	{
		// Arrange
		DeviceLockoutGuard guard = Guard(new ManualTimeProvider(), maxRefusals: 3);
		await RefuseAsync(guard, Attempt(), 3);

		// Act
		ConnectionGuardDecision other = await AskAsync(guard, Attempt("device-b:22"), Ct);
		ConnectionGuardDecision first = await AskAsync(guard, Attempt(), Ct);

		// Assert
		Assert.True(other.Allowed);
		Assert.False(first.Allowed);
		Assert.Equal(0, guard.RefusalsOf("device-b:22", FINGERPRINT));
	}

	/// <summary>
	/// Verifies that credentials with another hash are another pair: they are allowed after the first pair tripped, they start at zero (two refusals still allow them and a third locks them), and the first pair keeps its count and its cooldown.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task EvaluateAsync_WithAnotherCredentialHash_StartsANewCount_AndTheOldPairKeepsItsLock()
	{
		// Arrange
		DeviceLockoutGuard guard = Guard(new ManualTimeProvider(), maxRefusals: 3);
		await RefuseAsync(guard, Attempt(), 3);
		ConnectionAttempt rotated = Attempt(fingerprint: "fingerprint-2");

		// Act and Assert
		Assert.True((await AskAsync(guard, rotated, Ct)).Allowed);
		Assert.Equal(0, guard.RefusalsOf(DEVICE, "fingerprint-2"));
		await RefuseAsync(guard, rotated, 2);
		Assert.True((await AskAsync(guard, rotated, Ct)).Allowed);
		await RefuseAsync(guard, rotated, 1);
		Assert.False((await AskAsync(guard, rotated, Ct)).Allowed);
		Assert.False((await AskAsync(guard, Attempt(), Ct)).Allowed);
		Assert.Equal(3, guard.RefusalsOf(DEVICE, FINGERPRINT));
		Assert.Equal(2, guard.TrackedEntries);
	}

	/// <summary>
	/// Verifies that fingerprints are compared exactly: two fingerprints that differ only in case are two sets of credentials.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task EvaluateAsync_ComparesFingerprintsWithoutIgnoringCase()
	{
		// Arrange
		DeviceLockoutGuard guard = Guard(new ManualTimeProvider(), maxRefusals: 2);
		await RefuseAsync(guard, Attempt(fingerprint: "AbCd"), 1);
		await RefuseAsync(guard, Attempt(fingerprint: "abcd"), 1);

		// Act and Assert
		Assert.Equal(1, guard.RefusalsOf(DEVICE, "AbCd"));
		Assert.Equal(1, guard.RefusalsOf(DEVICE, "abcd"));
		Assert.True((await AskAsync(guard, Attempt(fingerprint: "AbCd"), Ct)).Allowed);
		Assert.Equal(2, guard.TrackedEntries);
	}

	/// <summary>
	/// Verifies that the identity of a device is compared ignoring case, so two spellings of one host share a count: a refusal under each spelling and one more under the first reach a limit of three.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task EvaluateAsync_ComparesIdentitiesIgnoringCase()
	{
		// Arrange
		DeviceLockoutGuard guard = Guard(new ManualTimeProvider(), maxRefusals: 3);
		await RefuseAsync(guard, Attempt("Core-SW-01"), 1);
		await RefuseAsync(guard, Attempt("core-sw-01"), 1);
		await RefuseAsync(guard, Attempt("CORE-sw-01"), 1);

		// Act
		ConnectionGuardDecision decision = await AskAsync(guard, Attempt("core-SW-01"), Ct);

		// Assert
		Assert.False(decision.Allowed);
		Assert.Equal(1, guard.TrackedEntries);
	}

	/// <summary>
	/// Verifies that the credential domain and the purpose of a connection do not separate counts: the guard protects the account on the device, and every client and every connection of the process reaches it the same way.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task EvaluateAsync_CountsAcrossCredentialDomainsAndPurposes()
	{
		// Arrange
		DeviceLockoutGuard guard = Guard(new ManualTimeProvider(), maxRefusals: 3);
		await RefuseAsync(guard, Attempt(domain: null), 1);
		await RefuseAsync(guard, Attempt(domain: "lab"), 1);
		await RefuseAsync(guard, Attempt(purpose: ConnectionPurpose.FileChannel), 1);

		// Act
		ConnectionGuardDecision decision = await AskAsync(guard, Attempt(domain: "other"), Ct);

		// Assert
		Assert.False(decision.Allowed);
		Assert.Equal(1, guard.TrackedEntries);
	}
}
