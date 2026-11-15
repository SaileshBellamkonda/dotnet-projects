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
public sealed class LockoutGuardTests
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

	/// <summary>
	/// Verifies that a reset of a device clears its count and its cooldown, for every set of credentials, ignoring the case of the identity, tells whether it held anything, and leaves the other devices as they are.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Reset_ForgetsEveryPairOfTheDevice_AndNoOtherDevice()
	{
		// Arrange
		DeviceLockoutGuard guard = Guard(new ManualTimeProvider(), maxRefusals: 3);
		await RefuseAsync(guard, Attempt("Device-A:22"), 3);
		await RefuseAsync(guard, Attempt("device-a:22", "fingerprint-2"), 1);
		await RefuseAsync(guard, Attempt("device-b:22"), 3);
		await RefuseAsync(guard, Attempt("device-a:222"), 3);
		await RefuseAsync(guard, Attempt("my-device-a:22"), 3);

		// Act
		bool reset = guard.Reset("DEVICE-A:22");

		// Assert
		Assert.True(reset);
		Assert.True((await AskAsync(guard, Attempt(), Ct)).Allowed);
		Assert.Equal(0, guard.RefusalsOf(DEVICE, FINGERPRINT));
		Assert.Equal(0, guard.RefusalsOf(DEVICE, "fingerprint-2"));
		Assert.False((await AskAsync(guard, Attempt("device-b:22"), Ct)).Allowed);
		Assert.False((await AskAsync(guard, Attempt("device-a:222"), Ct)).Allowed);
		Assert.False((await AskAsync(guard, Attempt("my-device-a:22"), Ct)).Allowed);
		Assert.Equal(3, guard.TrackedEntries);
	}

	/// <summary>
	/// Verifies that a reset names a device exactly as the identity of the device is built, which is trimmed: white space around the name does not make a reset miss the device.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Reset_WithWhiteSpaceAroundTheDevice_MatchesTheTrimmedIdentity()
	{
		// Arrange
		DeviceLockoutGuard guard = Guard(new ManualTimeProvider(), maxRefusals: 1);
		await RefuseAsync(guard, Attempt(), 1);

		// Act
		bool reset = guard.Reset("  device-a:22\t");

		// Assert
		Assert.True(reset);
		Assert.Equal(0, guard.TrackedEntries);
	}

	/// <summary>
	/// Verifies that the guard counts again from zero after a reset: the next refusals need the whole limit to lock the device.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Reset_StartsTheCountAgainFromZero()
	{
		// Arrange
		DeviceLockoutGuard guard = Guard(new ManualTimeProvider(), maxRefusals: 3);
		await RefuseAsync(guard, Attempt(), 3);
		_ = guard.Reset(DEVICE);

		// Act
		await RefuseAsync(guard, Attempt(), 2);

		// Assert
		Assert.True((await AskAsync(guard, Attempt(), Ct)).Allowed);
		await RefuseAsync(guard, Attempt(), 1);
		Assert.False((await AskAsync(guard, Attempt(), Ct)).Allowed);
	}

	/// <summary>
	/// Verifies that a reset of a device the guard holds nothing for says so and changes nothing.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Reset_OfADeviceWithoutHistory_ReturnsFalse_AndChangesNothing()
	{
		// Arrange
		DeviceLockoutGuard guard = Guard(new ManualTimeProvider(), maxRefusals: 3);
		await RefuseAsync(guard, Attempt(), 3);

		// Act
		bool reset = guard.Reset("device-b:22");

		// Assert
		Assert.False(reset);
		Assert.Equal(1, guard.TrackedEntries);
		Assert.False((await AskAsync(guard, Attempt(), Ct)).Allowed);
	}

	/// <summary>
	/// Verifies that a reset refuses a device that is missing, empty or blank.
	/// </summary>
	[Fact]
	public void Reset_WithoutADevice_Throws()
	{
		// Arrange
		DeviceLockoutGuard guard = Guard(new ManualTimeProvider());

		// Act and Assert
		Assert.Equal("device", Assert.Throws<ArgumentNullException>(() => guard.Reset(null!)).ParamName);
		Assert.Equal("device", Assert.Throws<ArgumentException>(() => guard.Reset(string.Empty)).ParamName);
		Assert.Equal("device", Assert.Throws<ArgumentException>(() => guard.Reset("  ")).ParamName);
	}

	/// <summary>
	/// Verifies that the guard refuses a missing attempt and a missing outcome, and a missing option set or clock when it is created.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Members_WithoutTheirArguments_Throw()
	{
		// Arrange
		DeviceLockoutGuard guard = Guard(new ManualTimeProvider());

		// Act and Assert
		Assert.Equal("attempt", (await Assert.ThrowsAsync<ArgumentNullException>(async () => await guard.EvaluateAsync(null!, Ct))).ParamName);
		Assert.Equal("attempt", (await Assert.ThrowsAsync<ArgumentNullException>(async () => await guard.ObserveAsync(null!, Connected()))).ParamName);
		Assert.Equal("outcome", (await Assert.ThrowsAsync<ArgumentNullException>(async () => await guard.ObserveAsync(Attempt(), null!))).ParamName);
		Assert.Equal("options", Assert.Throws<ArgumentNullException>(() => new DeviceLockoutGuard(null!, new ManualTimeProvider())).ParamName);
		Assert.Equal("time", Assert.Throws<ArgumentNullException>(() => new DeviceLockoutGuard(new LockoutGuardOptions(), null!)).ParamName);
	}

	/// <summary>
	/// Verifies that the key of a pair prints neither the device nor the fingerprint, so a log of a key cannot leak either.
	/// </summary>
	[Fact]
	public void AttemptKey_ToString_PrintsNeitherTheDeviceNorTheFingerprint()
	{
		// Arrange
		DeviceLockoutGuard.AttemptKey key = new("secret-device-name:22", "secret-fingerprint-value");

		// Act
		string text = key.ToString();

		// Assert
		Assert.DoesNotContain("secret-device-name", text, StringComparison.Ordinal);
		Assert.DoesNotContain("secret-fingerprint-value", text, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that two keys of the same device, whatever the case of its identity, and the same fingerprint are equal as keys and as objects, and that another device or another fingerprint is not.
	/// </summary>
	[Fact]
	public void AttemptKey_Equals_ComparesTheDeviceIgnoringCase_AndTheFingerprintExactly()
	{
		// Arrange
		DeviceLockoutGuard.AttemptKey key = new("Device-A:22", "fingerprint-1");

		// Act and Assert
		Assert.True(key.Equals((object)new DeviceLockoutGuard.AttemptKey("device-a:22", "fingerprint-1")));
		Assert.True(key.Equals(new DeviceLockoutGuard.AttemptKey("DEVICE-A:22", "fingerprint-1")));
		Assert.False(key.Equals((object)new DeviceLockoutGuard.AttemptKey("device-a:22", "Fingerprint-1")));
		Assert.False(key.Equals((object)new DeviceLockoutGuard.AttemptKey("device-b:22", "fingerprint-1")));
		Assert.False(key.Equals("Device-A:22"));
		Assert.Equal(key.GetHashCode(), new DeviceLockoutGuard.AttemptKey("device-a:22", "fingerprint-1").GetHashCode());
	}

	/// <summary>
	/// Verifies that a fleet that has more failing pairs than the table holds, failing round-robin within one cooldown, still lets the pairs that are in the table reach the limit: with room for two pairs and three pairs that fail in turn, the first two are
	/// locked, and the third is never counted and so is never refused. A table that replaced the pair that was counted least recently, or the one with the lowest count, would push every pair out before its next refusal and lock none.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ObserveAsync_OfMoreFailingPairsThanTheTable_WithinOneCooldown_LetsTheFirstPairsReachTheLimit()
	{
		// Arrange
		ManualTimeProvider clock = new();
		DeviceLockoutGuard guard = Guard(clock, maxRefusals: 3, cooldown: _cooldown, capacity: 2);
		string[] devices = ["device-x:22", "device-y:22", "device-z:22"];

		// Act: three rounds in which each of the three pairs fails once, a second apart
		for (int round = 0; round < 3; round++)
		{
			foreach (string device in devices)
			{
				await RefuseAsync(guard, Attempt(device), 1);
				clock.Advance(TimeSpan.FromSeconds(1));
			}
		}

		// Assert
		Assert.False((await AskAsync(guard, Attempt("device-x:22"), Ct)).Allowed);
		Assert.False((await AskAsync(guard, Attempt("device-y:22"), Ct)).Allowed);
		Assert.True((await AskAsync(guard, Attempt("device-z:22"), Ct)).Allowed);
		Assert.Equal(0, guard.RefusalsOf("device-z:22", FINGERPRINT));
		Assert.Equal(2, guard.TrackedEntries);
	}

	/// <summary>
	/// Verifies the edge of the idle time on the side that keeps the pair: a pair that was counted one tick less than a cooldown ago is not replaced, the new pair is not counted, and the table is unchanged.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ObserveAsync_OfANewPair_DoesNotReplaceAPairThatWasCountedOneTickLessThanACooldownAgo()
	{
		// Arrange
		ManualTimeProvider clock = new();
		DeviceLockoutGuard guard = Guard(clock, maxRefusals: 3, cooldown: _cooldown, capacity: 1);
		await RefuseAsync(guard, Attempt("device-x:22"), 1);
		clock.Advance(TimeSpan.FromMinutes(15) - TimeSpan.FromTicks(1));

		// Act
		await RefuseAsync(guard, Attempt("device-y:22"), 1);

		// Assert
		Assert.Equal(1, guard.TrackedEntries);
		Assert.Equal(1, guard.RefusalsOf("device-x:22", FINGERPRINT));
		Assert.Equal(0, guard.RefusalsOf("device-y:22", FINGERPRINT));
	}

	/// <summary>
	/// Verifies the edge of the idle time on the side that replaces the pair: a pair that was counted exactly one cooldown ago is replaced by the new pair.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ObserveAsync_OfANewPair_ReplacesAPairThatWasCountedExactlyOneCooldownAgo()
	{
		// Arrange
		ManualTimeProvider clock = new();
		DeviceLockoutGuard guard = Guard(clock, maxRefusals: 3, cooldown: _cooldown, capacity: 1);
		await RefuseAsync(guard, Attempt("device-x:22"), 1);
		clock.Advance(_cooldown);

		// Act
		await RefuseAsync(guard, Attempt("device-y:22"), 1);

		// Assert
		Assert.Equal(1, guard.TrackedEntries);
		Assert.Equal(0, guard.RefusalsOf("device-x:22", FINGERPRINT));
		Assert.Equal(1, guard.RefusalsOf("device-y:22", FINGERPRINT));
	}

	/// <summary>
	/// Verifies that among the pairs that have been idle for a cooldown the one that was counted longest ago is replaced, and that a pair that has not been idle that long stays: with room for three pairs, the pairs counted at 0 seconds and 1 second are idle
	/// for a cooldown, the pair counted at ten minutes is not, and the new pair takes the place of the first.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ObserveAsync_OfANewPair_ReplacesTheIdlePairThatWasCountedLongestAgo()
	{
		// Arrange
		ManualTimeProvider clock = new();
		DeviceLockoutGuard guard = Guard(clock, maxRefusals: 3, cooldown: _cooldown, capacity: 3);
		await RefuseAsync(guard, Attempt("device-x:22"), 1);
		clock.Advance(TimeSpan.FromSeconds(1));
		await RefuseAsync(guard, Attempt("device-y:22"), 1);
		clock.Advance(TimeSpan.FromSeconds(599));
		await RefuseAsync(guard, Attempt("device-w:22"), 1);
		clock.Advance(TimeSpan.FromSeconds(301));

		// Act
		await RefuseAsync(guard, Attempt("device-z:22"), 1);

		// Assert
		Assert.Equal(3, guard.TrackedEntries);
		Assert.Equal(0, guard.RefusalsOf("device-x:22", FINGERPRINT));
		Assert.Equal(1, guard.RefusalsOf("device-y:22", FINGERPRINT));
		Assert.Equal(1, guard.RefusalsOf("device-w:22", FINGERPRINT));
		Assert.Equal(1, guard.RefusalsOf("device-z:22", FINGERPRINT));
	}

	/// <summary>
	/// Verifies that the pair that was counted longest ago is the one that is replaced, whatever the order in which the pairs entered the table: with room for two pairs, the pair that entered first was counted again after the other, so the other is the
	/// one that has been idle longest and is replaced.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ObserveAsync_OfANewPair_ReplacesThePairCountedLongestAgo_NotThePairThatEnteredFirst()
	{
		// Arrange
		ManualTimeProvider clock = new();
		DeviceLockoutGuard guard = Guard(clock, maxRefusals: 3, cooldown: _cooldown, capacity: 2);
		await RefuseAsync(guard, Attempt("device-x:22"), 1);
		clock.Advance(TimeSpan.FromSeconds(1));
		await RefuseAsync(guard, Attempt("device-y:22"), 1);
		clock.Advance(TimeSpan.FromSeconds(1));
		await RefuseAsync(guard, Attempt("device-x:22"), 1);
		clock.Advance(_cooldown);

		// Act
		await RefuseAsync(guard, Attempt("device-z:22"), 1);

		// Assert
		Assert.Equal(2, guard.TrackedEntries);
		Assert.Equal(2, guard.RefusalsOf("device-x:22", FINGERPRINT));
		Assert.Equal(0, guard.RefusalsOf("device-y:22", FINGERPRINT));
		Assert.Equal(1, guard.RefusalsOf("device-z:22", FINGERPRINT));
	}

	/// <summary>
	/// Verifies that the idle time is measured from the last refusal that was counted and not from the first: a pair that was counted at 0 and again ten minutes later has been idle for five minutes when fifteen minutes have passed, and the new pair does
	/// not replace it.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ObserveAsync_OfANewPair_DoesNotReplaceAPairThatWasCountedAgainWithinTheLastCooldown()
	{
		// Arrange
		ManualTimeProvider clock = new();
		DeviceLockoutGuard guard = Guard(clock, maxRefusals: 3, cooldown: _cooldown, capacity: 1);
		await RefuseAsync(guard, Attempt("device-x:22"), 1);
		clock.Advance(TimeSpan.FromMinutes(10));
		await RefuseAsync(guard, Attempt("device-x:22"), 1);
		clock.Advance(TimeSpan.FromMinutes(5));

		// Act
		await RefuseAsync(guard, Attempt("device-y:22"), 1);

		// Assert
		Assert.Equal(1, guard.TrackedEntries);
		Assert.Equal(2, guard.RefusalsOf("device-x:22", FINGERPRINT));
		Assert.Equal(0, guard.RefusalsOf("device-y:22", FINGERPRINT));
	}

	/// <summary>
	/// Verifies that a pair that is close to its lock survives a long stream of new pairs within one cooldown, the way a fleet that is larger than the table presents itself, and that its next refusal then locks it: with room for two pairs, a pair that was
	/// counted twice is still there, with its count, after five newcomers, and the third refusal refuses the next attempt.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ObserveAsync_OfAStreamOfNewPairs_DoesNotPushOutAPairThatIsCloseToItsLock_AndItsNextRefusalLocksIt()
	{
		// Arrange
		DeviceLockoutGuard guard = Guard(new ManualTimeProvider(), maxRefusals: 3, capacity: 2);
		await RefuseAsync(guard, Attempt("device-x:22"), 2);

		// Act
		for (int newcomer = 0; newcomer < 5; newcomer++)
		{
			await RefuseAsync(guard, Attempt($"newcomer-{newcomer}:22"), 1);
		}

		// Assert
		Assert.Equal(2, guard.TrackedEntries);
		Assert.Equal(2, guard.RefusalsOf("device-x:22", FINGERPRINT));
		Assert.True((await AskAsync(guard, Attempt("device-x:22"), Ct)).Allowed);
		await RefuseAsync(guard, Attempt("device-x:22"), 1);
		Assert.False((await AskAsync(guard, Attempt("device-x:22"), Ct)).Allowed);
		Assert.Equal(2, guard.TrackedEntries);
	}

	/// <summary>
	/// Verifies that a pair that is in a cooldown is never replaced, even when it is the pair that was counted first: with room for two pairs, one of them locked, the new pair is not counted while the other pair has not been idle for a cooldown, the
	/// locked pair stays locked, and when its cooldown has ended, so that it has been idle for a cooldown, it is replaced, while the other pair, which has not been idle that long, stays.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ObserveAsync_OfANewPair_NeverReplacesAPairThatIsInACooldown_EvenWhenItWasCountedFirst()
	{
		// Arrange
		ManualTimeProvider clock = new();
		DeviceLockoutGuard guard = Guard(clock, maxRefusals: 2, cooldown: _cooldown, capacity: 2);
		await RefuseAsync(guard, Attempt("device-x:22"), 2);
		clock.Advance(TimeSpan.FromSeconds(1));
		await RefuseAsync(guard, Attempt("device-y:22"), 1);
		clock.Advance(TimeSpan.FromMinutes(15) - TimeSpan.FromSeconds(1) - TimeSpan.FromTicks(1));

		// Act and Assert: the locked pair is still in its cooldown and the other pair is not idle, so the new pair is not counted
		await RefuseAsync(guard, Attempt("device-z:22"), 1);
		Assert.Equal(2, guard.TrackedEntries);
		Assert.Equal(0, guard.RefusalsOf("device-z:22", FINGERPRINT));
		Assert.Equal(1, guard.RefusalsOf("device-y:22", FINGERPRINT));
		Assert.False((await AskAsync(guard, Attempt("device-x:22"), Ct)).Allowed);

		// the cooldown has ended one tick later: the pair that was locked has been idle for a cooldown and is replaced
		clock.Advance(TimeSpan.FromTicks(1));
		await RefuseAsync(guard, Attempt("device-z:22"), 1);
		Assert.Equal(2, guard.TrackedEntries);
		Assert.Equal(0, guard.RefusalsOf("device-x:22", FINGERPRINT));
		Assert.Equal(1, guard.RefusalsOf("device-y:22", FINGERPRINT));
		Assert.Equal(1, guard.RefusalsOf("device-z:22", FINGERPRINT));
	}

	/// <summary>
	/// Verifies what happens when no pair can be replaced because every pair is in a cooldown: the new pair is not counted and no cooldown is given up. Once the cooldowns have ended, the pair that was counted longest ago is replaced.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ObserveAsync_WhenEveryPairIsInACooldown_DoesNotCountTheNewPair_UntilACooldownEnds()
	{
		// Arrange
		ManualTimeProvider clock = new();
		DeviceLockoutGuard guard = Guard(clock, maxRefusals: 2, cooldown: _cooldown, capacity: 2);
		await RefuseAsync(guard, Attempt("device-x:22"), 2);
		await RefuseAsync(guard, Attempt("device-y:22"), 2);

		// Act
		await RefuseAsync(guard, Attempt("device-z:22"), 1);

		// Assert: not counted, both cooldowns kept
		Assert.Equal(2, guard.TrackedEntries);
		Assert.Equal(0, guard.RefusalsOf("device-z:22", FINGERPRINT));
		Assert.False((await AskAsync(guard, Attempt("device-x:22"), Ct)).Allowed);
		Assert.False((await AskAsync(guard, Attempt("device-y:22"), Ct)).Allowed);

		// the cooldowns have ended: the pair that was counted longest ago is replaced
		clock.Advance(_cooldown);
		await RefuseAsync(guard, Attempt("device-z:22"), 1);
		Assert.Equal(2, guard.TrackedEntries);
		Assert.Equal(0, guard.RefusalsOf("device-x:22", FINGERPRINT));
		Assert.Equal(2, guard.RefusalsOf("device-y:22", FINGERPRINT));
		Assert.Equal(1, guard.RefusalsOf("device-z:22", FINGERPRINT));
	}

	/// <summary>
	/// Verifies that a count that was already tracked is still counted when the table is full: only a new pair needs room.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ObserveAsync_OfATrackedPairAtTheCapacity_NeedsNoRoom()
	{
		// Arrange
		DeviceLockoutGuard guard = Guard(new ManualTimeProvider(), maxRefusals: 3, capacity: 2);
		await RefuseAsync(guard, Attempt("device-x:22"), 1);
		await RefuseAsync(guard, Attempt("device-y:22"), 1);

		// Act
		await RefuseAsync(guard, Attempt("device-x:22"), 1);
		await RefuseAsync(guard, Attempt("device-y:22"), 1);

		// Assert
		Assert.Equal(2, guard.TrackedEntries);
		Assert.Equal(2, guard.RefusalsOf("device-x:22", FINGERPRINT));
		Assert.Equal(2, guard.RefusalsOf("device-y:22", FINGERPRINT));
	}

	/// <summary>
	/// Verifies that refusals of one pair that arrive together from many threads leave the count at the limit, make exactly one entry and lock the pair: the count never runs past the limit and the table never holds a second entry for the pair.
	/// The threads are released together by a gate, and the test waits for all of them without a sleep.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact(Timeout = 60_000)]
	public async Task ObserveAsync_OfManyConcurrentRefusalsOfOnePair_LeavesTheCountAtTheLimit()
	{
		// Arrange
		const int callers = 64;
		DeviceLockoutGuard guard = Guard(new ManualTimeProvider(), maxRefusals: 5);
		TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
		Task[] tasks = [.. Enumerable.Range(0, callers).Select(caller => Task.Run(async () =>
		{
			await gate.Task;
			await guard.ObserveAsync(Attempt(), Refused());
			_ = await guard.EvaluateAsync(Attempt(), Ct);
		}, Ct))];

		// Act
		gate.SetResult();
		await Task.WhenAll(tasks).WaitAsync(TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(5, guard.RefusalsOf(DEVICE, FINGERPRINT));
		Assert.Equal(1, guard.TrackedEntries);
		Assert.False((await AskAsync(guard, Attempt(), Ct)).Allowed);
	}

	/// <summary>
	/// Verifies that once the refusals that reach the limit have all completed, no attempt that starts afterwards is allowed, however many ask at once: in many rounds, the callers that refuse are released together by a gate, and then the callers that ask are
	/// released together by another gate, and every answer is a refusal.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact(Timeout = 120_000)]
	public async Task ObserveAsync_OfConcurrentRefusalsThatReachTheLimit_LocksBeforeAnyLaterAttemptIsAllowed()
	{
		// Arrange
		const int rounds = 25;
		const int limit = 8;
		const int askers = 16;

		for (int round = 0; round < rounds; round++)
		{
			DeviceLockoutGuard guard = Guard(new ManualTimeProvider(), maxRefusals: limit);
			TaskCompletionSource refuseGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
			Task[] refusals = [.. Enumerable.Range(0, limit).Select(caller => Task.Run(async () =>
			{
				await refuseGate.Task;
				await guard.ObserveAsync(Attempt(), Refused());
			}, Ct))];

			// Act
			refuseGate.SetResult();
			await Task.WhenAll(refusals).WaitAsync(TestContext.Current.CancellationToken);
			TaskCompletionSource askGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
			Task<bool>[] questions = [.. Enumerable.Range(0, askers).Select(caller => Task.Run(async () =>
			{
				await askGate.Task;
				return (await guard.EvaluateAsync(Attempt(), Ct)).Allowed;
			}, Ct))];
			askGate.SetResult();
			bool[] allowed = await Task.WhenAll(questions).WaitAsync(TestContext.Current.CancellationToken);

			// Assert
			Assert.DoesNotContain(true, allowed);
			Assert.Equal(limit, guard.RefusalsOf(DEVICE, FINGERPRINT));
		}
	}

	/// <summary>
	/// Verifies that refusals of many different devices that arrive together from many threads never make the table larger than its capacity.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact(Timeout = 60_000)]
	public async Task ObserveAsync_OfManyConcurrentDevicesBeyondTheCapacity_KeepsTheTableAtTheCapacity()
	{
		// Arrange
		const int devices = 200;
		DeviceLockoutGuard guard = Guard(new ManualTimeProvider(), maxRefusals: 3, capacity: 50);
		TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
		Task[] tasks = [.. Enumerable.Range(0, devices).Select(index => Task.Run(async () =>
		{
			await gate.Task;
			await guard.ObserveAsync(Attempt($"device-{index}:22"), Refused());
		}, Ct))];

		// Act
		gate.SetResult();
		await Task.WhenAll(tasks).WaitAsync(TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(50, guard.TrackedEntries);
	}
}
