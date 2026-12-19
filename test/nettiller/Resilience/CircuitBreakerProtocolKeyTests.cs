// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the tests set the experimental protocol of an attempt

namespace GoldBull.NetTiller.Resilience;

/// <summary>
/// The circuit of an endpoint protocol: a device has one for each protocol beside the one of its command line, which an attempt without a protocol uses.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CircuitBreakerProtocolKeyTests
{
	private const string DEVICE = "edge-1";

	private static ConnectionAttempt Over(string? protocol, string identity = DEVICE) => new()
	{
		Operation = CircuitBreakerFixtures.Attempt(identity).Operation,
		Number = 1,
		MaxAttempts = 1,
		Purpose = protocol is null ? ConnectionPurpose.Session : ConnectionPurpose.Endpoint,
		CredentialFingerprint = "fingerprint-1",
		Protocol = protocol,
	};

	private static async Task FailAsync(CircuitBreakerGuard guard, string? protocol, int times, string identity = DEVICE)
	{
		for (int attempt = 0; attempt < times; attempt++)
		{
			await guard.ObserveAsync(Over(protocol, identity), CircuitBreakerFixtures.ConnectFailed());
		}
	}

	private static async Task<bool> AllowedAsync(CircuitBreakerGuard guard, string? protocol, string identity = DEVICE) =>
		(await CircuitBreakerFixtures.AskAsync(guard, Over(protocol, identity))).Allowed;

	[Theory]
	[InlineData("EDGE-1", "echo", true)]
	[InlineData("edge-2", "echo", false)]
	[InlineData("edge-1", "other", false)]
	[InlineData("edge-1", null, false)]
	public void ACircuitKey_ComparesTheDeviceWithoutRegardToCaseAndTheProtocolExactly(string identity, string? protocol, bool same)
	{
		// Arrange
		CircuitBreakerGuard.CircuitKey key = new(DEVICE, "echo");
		CircuitBreakerGuard.CircuitKey other = new(identity, protocol);

		// Act
		bool equal = key.Equals(other);

		// Assert
		Assert.Equal(same, equal);
		Assert.Equal(same, key.GetHashCode() == other.GetHashCode());
	}

	[Fact]
	public async Task ACircuitOfAProtocol_OpensForThatProtocolOnly()
	{
		// Arrange
		CircuitBreakerGuard guard = CircuitBreakerFixtures.Guard(new ManualTimeProvider(), threshold: 2);

		// Act
		await FailAsync(guard, "echo", times: 2);

		// Assert
		Assert.False(await AllowedAsync(guard, "echo"));
		Assert.False(await AllowedAsync(guard, "echo", "EDGE-1"));
		Assert.True(await AllowedAsync(guard, protocol: null));
		Assert.True(await AllowedAsync(guard, "other"));
		Assert.Equal(BreakerState.Open, guard.StateOf(DEVICE, "echo"));
		Assert.Equal(BreakerState.Closed, guard.StateOf(DEVICE));
	}

	// The circuit of the command line is the one that the identity alone names, as it was before there were protocols.
	[Fact]
	public async Task TheCircuitOfTheCommandLine_IsKeptByTheIdentityAlone()
	{
		// Arrange
		CircuitBreakerGuard guard = CircuitBreakerFixtures.Guard(new ManualTimeProvider(), threshold: 2);

		// Act
		await FailAsync(guard, protocol: null, times: 2);

		// Assert
		Assert.Equal(BreakerState.Open, guard.StateOf(DEVICE));
		Assert.False(await AllowedAsync(guard, protocol: null));
		Assert.True(await AllowedAsync(guard, "echo"));
		Assert.Equal(1, guard.TrackedDevices);
	}

	[Fact]
	public async Task FailuresOfDifferentProtocols_AreNotAdded()
	{
		// Arrange
		CircuitBreakerGuard guard = CircuitBreakerFixtures.Guard(new ManualTimeProvider(), threshold: 2);

		// Act
		await FailAsync(guard, protocol: null, times: 1);
		await FailAsync(guard, "echo", times: 1);
		await FailAsync(guard, "other", times: 1);

		// Assert
		Assert.True(await AllowedAsync(guard, protocol: null));
		Assert.True(await AllowedAsync(guard, "echo"));
		Assert.True(await AllowedAsync(guard, "other"));
		Assert.Equal(3, guard.TrackedDevices);
	}

	// A protocol that connects again clears its own circuit, not the one of the command line.
	[Fact]
	public async Task ASuccessOfAProtocol_ClearsItsOwnCircuitOnly()
	{
		// Arrange
		CircuitBreakerGuard guard = CircuitBreakerFixtures.Guard(new ManualTimeProvider(), threshold: 3);
		await FailAsync(guard, protocol: null, times: 1);
		await FailAsync(guard, "echo", times: 1);

		// Act
		await guard.ObserveAsync(Over("echo"), CircuitBreakerFixtures.Connected());

		// Assert
		Assert.Equal(1, guard.TrackedDevices);
	}

	// The bound of the table counts circuits, so a device takes one entry for each protocol that fails.
	[Fact]
	public async Task TheBoundOfTheTable_CountsTheCircuitOfEachProtocol()
	{
		// Arrange
		ManualTimeProvider time = new();
		CircuitBreakerGuard guard = CircuitBreakerFixtures.Guard(time, threshold: 1, capacity: 2);

		// Act
		await FailAsync(guard, protocol: null, times: 1);
		await FailAsync(guard, "echo", times: 1);
		await FailAsync(guard, "other", times: 1);

		// Assert
		Assert.Equal(2, guard.TrackedDevices);
		Assert.True(await AllowedAsync(guard, "other"));
	}
}
