// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the tests read the experimental protocol of an attempt

using GoldBull.NetTiller.Resilience.Lockout;

namespace GoldBull.NetTiller.Resilience;

/// <summary>
/// Pins the keys that the guards judge a command-line attempt by: an attempt names no protocol, and an SSH and a Telnet attempt of one device share the circuit, the lockout count and the bucket. A guard that judges by protocol must leave these keys as they are.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class GuardKeyProtocolTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <summary>
	/// Verifies that the circuit of a device is judged by its identity alone: a failure over SSH and one over Telnet open one circuit.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task CircuitBreaker_ForSshAndTelnetAttempts_KeepsOneCircuitByIdentity()
	{
		// Arrange
		CircuitBreakerGuard guard = CircuitBreakerFixtures.Guard(new ManualTimeProvider(), threshold: 2);
		ConnectionAttempt ssh = Over("ssh", CircuitBreakerFixtures.Attempt());
		ConnectionAttempt telnet = Over("telnet", CircuitBreakerFixtures.Attempt());

		// Act
		await guard.ObserveAsync(ssh, CircuitBreakerFixtures.ConnectFailed());
		await guard.ObserveAsync(telnet, CircuitBreakerFixtures.ConnectFailed());
		ConnectionGuardDecision decision = await CircuitBreakerFixtures.AskAsync(guard, ssh);

		// Assert
		Assert.Null(ssh.Protocol);
		Assert.Null(telnet.Protocol);
		Assert.False(decision.Allowed);
		Assert.Equal(1, guard.TrackedDevices);
	}

	/// <summary>
	/// Verifies that the lockout count of an account is kept by the identity and the fingerprint: a refusal over SSH and one over Telnet count together.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Lockout_ForSshAndTelnetAttempts_CountsByIdentityAndFingerprint()
	{
		// Arrange
		DeviceLockoutGuard guard = LockoutGuardFixtures.Guard(new ManualTimeProvider(), maxRefusals: 2);
		ConnectionAttempt ssh = Over("ssh", LockoutGuardFixtures.Attempt());
		ConnectionAttempt telnet = Over("telnet", LockoutGuardFixtures.Attempt());

		// Act
		await guard.ObserveAsync(ssh, LockoutGuardFixtures.Refused());
		await guard.ObserveAsync(telnet, LockoutGuardFixtures.Refused());
		ConnectionGuardDecision decision = await LockoutGuardFixtures.AskAsync(guard, ssh, Ct);

		// Assert
		Assert.False(decision.Allowed);
		Assert.Equal(1, guard.TrackedEntries);
	}

	/// <summary>
	/// Verifies that the bucket of a device is chosen without the session protocol: SSH and Telnet attempts take from one bucket.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task TokenBucket_ForSshAndTelnetAttempts_TakesFromOneBucket()
	{
		// Arrange
		TokenBucketGuard guard = TokenBucketFixtures.Guard(new ManualTimeProvider(), burst: 2);
		ConnectionAttempt ssh = Over("ssh", TokenBucketFixtures.Attempt());
		ConnectionAttempt telnet = Over("telnet", TokenBucketFixtures.Attempt());

		// Act
		ConnectionGuardDecision first = await TokenBucketFixtures.AskAsync(guard, ssh);
		ConnectionGuardDecision second = await TokenBucketFixtures.AskAsync(guard, telnet);
		ConnectionGuardDecision third = await TokenBucketFixtures.AskAsync(guard, ssh);

		// Assert
		Assert.True(first.Allowed);
		Assert.True(second.Allowed);
		Assert.False(third.Allowed);
		Assert.Equal(1, guard.TrackedKeys);
	}

	private static ConnectionAttempt Over(string sessionProtocol, ConnectionAttempt attempt) => new()
	{
		Operation = attempt.Operation with { TransportName = sessionProtocol },
		Number = attempt.Number,
		MaxAttempts = attempt.MaxAttempts,
		Purpose = attempt.Purpose,
		CredentialFingerprint = attempt.CredentialFingerprint,
	};
}
