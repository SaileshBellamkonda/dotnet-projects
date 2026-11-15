// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Resilience.Lockout;

/// <summary>
/// What the tests of the lockout guard share: attempts and outcomes as the client hands them to a guard, and a guard built over a manual clock with small limits.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
internal static class LockoutGuardFixtures
{
	/// <summary>The identity of the device the attempts are for unless a test names another.</summary>
	internal const string DEVICE = "device-a:22";

	/// <summary>The fingerprint of the credentials the attempts carry unless a test names another.</summary>
	internal const string FINGERPRINT = "fingerprint-1";

	/// <summary>Creates an attempt as the client hands it to a guard.</summary>
	/// <param name="identity">The identity of the device.</param>
	/// <param name="fingerprint">The fingerprint of the credentials.</param>
	/// <param name="domain">The credential domain, <see langword="null"/> for the default domain.</param>
	/// <param name="purpose">What the connection is for.</param>
	/// <returns>The attempt.</returns>
	internal static ConnectionAttempt Attempt(string identity = DEVICE, string fingerprint = FINGERPRINT, string? domain = null, ConnectionPurpose purpose = ConnectionPurpose.Session) => new()
	{
		Operation = new PolicyContext
		{
			Kind = DeviceOperationKind.SendCommand,
			Host = "device-a",
			Port = 22,
			DeviceType = "linux",
			Identity = identity,
			CredentialDomain = domain,
		},
		Number = 1,
		MaxAttempts = 1,
		Purpose = purpose,
		CredentialFingerprint = fingerprint,
	};

	/// <summary>Creates the outcome of an attempt that the device refused the credentials of.</summary>
	/// <returns>The outcome.</returns>
	internal static ConnectionAttemptOutcome Refused() => new() { Result = ConnectionAttemptResult.Failed, FailureKind = NetTillerFailureKind.AuthenticationFailed, IsDeviceRefusal = true };

	/// <summary>Creates the outcome of an attempt that connected.</summary>
	/// <returns>The outcome.</returns>
	internal static ConnectionAttemptOutcome Connected() => new() { Result = ConnectionAttemptResult.Connected };

	/// <summary>Creates a guard with the limits a test names.</summary>
	/// <param name="clock">The clock of the cooldown.</param>
	/// <param name="maxRefusals">The refusals after which the guard refuses attempts.</param>
	/// <param name="cooldown">The cooldown; fifteen minutes when omitted.</param>
	/// <param name="capacity">The most pairs the guard keeps.</param>
	/// <returns>The guard.</returns>
	internal static DeviceLockoutGuard Guard(ManualTimeProvider clock, int maxRefusals = 3, TimeSpan? cooldown = null, int capacity = 16384) =>
		new(new LockoutGuardOptions { MaxRefusals = maxRefusals, Cooldown = cooldown ?? TimeSpan.FromMinutes(15), MaxTrackedEntries = capacity }, clock);

	/// <summary>Tells the guard that the device refused the credentials of an attempt, several times.</summary>
	/// <param name="guard">The guard.</param>
	/// <param name="attempt">The attempt.</param>
	/// <param name="times">How many refusals.</param>
	/// <returns>A task that completes when the guard has been told.</returns>
	internal static async Task RefuseAsync(DeviceLockoutGuard guard, ConnectionAttempt attempt, int times)
	{
		for (int count = 0; count < times; count++)
		{
			await guard.ObserveAsync(attempt, Refused());
		}
	}

	/// <summary>Asks the guard whether an attempt may be made.</summary>
	/// <param name="guard">The guard.</param>
	/// <param name="attempt">The attempt.</param>
	/// <param name="cancellationToken">The token of the test.</param>
	/// <returns>The decision.</returns>
	internal static async Task<ConnectionGuardDecision> AskAsync(DeviceLockoutGuard guard, ConnectionAttempt attempt, CancellationToken cancellationToken) => await guard.EvaluateAsync(attempt, cancellationToken);
}
