// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Resilience;

/// <summary>
/// What the tests of the circuit breaker share: the attempts and the outcomes a client hands a connection guard, and the guard over a fake clock. Nothing here is a double of the client: the tests that need a client build one from the container.
/// </summary>
internal static class CircuitBreakerFixtures
{
	/// <summary>The identity of the device most tests use.</summary>
	internal const string DEVICE = "device-a:22";

	/// <summary>Creates an attempt for a device, the way the client builds one.</summary>
	/// <param name="identity">The identity of the device.</param>
	/// <param name="domain">The credential domain, or <see langword="null"/> for the default domain.</param>
	/// <param name="number">The number of the attempt.</param>
	/// <returns>A new attempt; every call makes another instance, which is how the client makes one for every attempt.</returns>
	internal static ConnectionAttempt Attempt(string identity = DEVICE, string? domain = null, int number = 1) => new()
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
		Number = number,
		MaxAttempts = 3,
		Purpose = ConnectionPurpose.Session,
		CredentialFingerprint = "fingerprint-1",
	};

	/// <summary>Creates the outcome of an attempt that connected.</summary>
	/// <returns>The outcome.</returns>
	internal static ConnectionAttemptOutcome Connected() => new() { Result = ConnectionAttemptResult.Connected };

	/// <summary>Creates the outcome of an attempt that failed to connect.</summary>
	/// <returns>The outcome, with the failure kind <see cref="NetTillerFailureKind.ConnectFailed"/>.</returns>
	internal static ConnectionAttemptOutcome ConnectFailed() => Failed(NetTillerFailureKind.ConnectFailed);

	/// <summary>Creates the outcome of an attempt that failed.</summary>
	/// <param name="kind">The failure kind, or <see langword="null"/> for a failure that is not classified.</param>
	/// <param name="deviceRefusal">Whether the device refused the credentials.</param>
	/// <returns>The outcome.</returns>
	internal static ConnectionAttemptOutcome Failed(NetTillerFailureKind? kind, bool deviceRefusal = false) => new() { Result = ConnectionAttemptResult.Failed, FailureKind = kind, IsDeviceRefusal = deviceRefusal };

	/// <summary>Creates the outcome of an attempt that the caller cancelled.</summary>
	/// <returns>The outcome.</returns>
	internal static ConnectionAttemptOutcome Cancelled() => new() { Result = ConnectionAttemptResult.Cancelled };

	/// <summary>Creates the outcome of an attempt that was allowed and never made.</summary>
	/// <returns>The outcome.</returns>
	internal static ConnectionAttemptOutcome NotAttempted() => new() { Result = ConnectionAttemptResult.NotAttempted };

	/// <summary>Creates a guard with the options the tests use, over a fake clock.</summary>
	/// <param name="time">The clock.</param>
	/// <param name="threshold">The failures in a row that open a circuit.</param>
	/// <param name="cooldownSeconds">The cooldown, in seconds.</param>
	/// <param name="capacity">The most devices the guard keeps state for.</param>
	/// <returns>The guard.</returns>
	internal static CircuitBreakerGuard Guard(ManualTimeProvider time, int threshold = 3, int cooldownSeconds = 30, int capacity = 4096) =>
		new(new CircuitBreakerOptions { FailureThreshold = threshold, Cooldown = TimeSpan.FromSeconds(cooldownSeconds), MaxTrackedDevices = capacity }, time);

	/// <summary>Asks the guard about an attempt.</summary>
	/// <param name="guard">The guard.</param>
	/// <param name="attempt">The attempt.</param>
	/// <returns>The decision.</returns>
	internal static async Task<ConnectionGuardDecision> AskAsync(CircuitBreakerGuard guard, ConnectionAttempt attempt) =>
		await guard.EvaluateAsync(attempt, TestContext.Current.CancellationToken);

	/// <summary>Tells the guard that attempts for a device ended in a failure, one fresh attempt for each.</summary>
	/// <param name="guard">The guard.</param>
	/// <param name="device">The identity of the device.</param>
	/// <param name="times">How many attempts.</param>
	/// <param name="outcome">How they ended; a failure to connect when omitted.</param>
	/// <returns>A task that completes when the guard has been told.</returns>
	internal static async Task FailAsync(CircuitBreakerGuard guard, string device, int times, ConnectionAttemptOutcome? outcome = null)
	{
		for (int count = 0; count < times; count++)
		{
			await guard.ObserveAsync(Attempt(device), outcome ?? ConnectFailed());
		}
	}

	/// <summary>Opens the circuit of a device by failing to connect to it as often as the threshold says, and checks that it is open.</summary>
	/// <param name="guard">The guard.</param>
	/// <param name="device">The identity of the device.</param>
	/// <param name="threshold">The threshold the guard was made with.</param>
	/// <returns>A task that completes when the circuit is open.</returns>
	internal static async Task OpenAsync(CircuitBreakerGuard guard, string device, int threshold = 3)
	{
		await FailAsync(guard, device, threshold);
		Assert.Equal(BreakerState.Open, guard.StateOf(device));
	}
}
