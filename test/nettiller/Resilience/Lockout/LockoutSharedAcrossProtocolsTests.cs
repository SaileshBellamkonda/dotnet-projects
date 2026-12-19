// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the tests set the experimental protocol of an attempt

using GoldBull.NetTiller.Resilience.Lockout;

namespace GoldBull.NetTiller.Resilience;

/// <summary>
/// The lockout count is of an account on a device and not of a protocol: a device that locks an account counts the refusals of every protocol together.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LockoutSharedAcrossProtocolsTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static ConnectionAttempt Over(string? protocol, string fingerprint = "fingerprint-1") => new()
	{
		Operation = LockoutGuardFixtures.Attempt().Operation,
		Number = 1,
		MaxAttempts = 1,
		Purpose = protocol is null ? ConnectionPurpose.Session : ConnectionPurpose.Endpoint,
		CredentialFingerprint = fingerprint,
		Protocol = protocol,
	};

	[Fact]
	public async Task RefusalsOverTheCommandLineAndOverAProtocol_CountTogether()
	{
		// Arrange
		DeviceLockoutGuard guard = LockoutGuardFixtures.Guard(new ManualTimeProvider(), maxRefusals: 2);

		// Act
		await guard.ObserveAsync(Over(protocol: null), LockoutGuardFixtures.Refused());
		await guard.ObserveAsync(Over("echo"), LockoutGuardFixtures.Refused());
		ConnectionGuardDecision commandLine = await LockoutGuardFixtures.AskAsync(guard, Over(protocol: null), Ct);
		ConnectionGuardDecision other = await LockoutGuardFixtures.AskAsync(guard, Over("other"), Ct);

		// Assert
		Assert.False(commandLine.Allowed);
		Assert.False(other.Allowed);
		Assert.Equal(1, guard.TrackedEntries);
	}

	// A token or a certificate has a fingerprint of its own, so it counts apart.
	[Fact]
	public async Task RefusalsOfAnotherCredential_DoNotCountTogether()
	{
		// Arrange
		DeviceLockoutGuard guard = LockoutGuardFixtures.Guard(new ManualTimeProvider(), maxRefusals: 2);

		// Act
		await guard.ObserveAsync(Over(protocol: null), LockoutGuardFixtures.Refused());
		await guard.ObserveAsync(Over("echo", "fingerprint-2"), LockoutGuardFixtures.Refused());
		ConnectionGuardDecision commandLine = await LockoutGuardFixtures.AskAsync(guard, Over(protocol: null), Ct);
		ConnectionGuardDecision echo = await LockoutGuardFixtures.AskAsync(guard, Over("echo", "fingerprint-2"), Ct);

		// Assert
		Assert.True(commandLine.Allowed);
		Assert.True(echo.Allowed);
	}
}
