// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>
/// Pins the scenarios of the endpoint contract that do not apply to NETCONF, with their reasons, so that no scenario is skipped without a change of this file.
/// </summary>
public sealed class NetConfHarnessCapabilityTests
{
	private static readonly string[] _notApplicable =
	[
		"CircuitBreaker_IsPerProtocol: The harness builds no runner with the circuit breaker.",
		"Lockout_IsSharedAcrossProtocolsForTheSameCredential: The harness builds no runner with the lockout guard.",
		"UnknownAccess_IsTreatedAsAWrite_ByTheShippedPolicyEngine: The harness builds no policy engine.",
		"DangerousOperation_IsDeniedWhenDenyListsAreInstalled: The harness builds no runner with the deny lists.",
		"Stream_IsRefusedAtOpen_ByPolicy: The harness declares no streams.",
		"Stream_OverflowFails_ByDefault: The harness declares no streams.",
		"Stream_DisposeEndsAudit: The harness declares no streams.",
		"LostLease_CancelsInFlightOperationsAndStreams: The harness declares no streams.",
		"Stream_UsesItsOwnPoolGroup: The harness declares no streams.",
		"Stream_FeedsMetrics: The harness declares no streams.",
		"Stream_Cancellation_ReturnsWithinTheBound: The harness declares no streams.",
	];

	/// <summary>
	/// Verifies which scenarios report themselves as not applicable. A scenario says so before it does anything, so every other outcome is left to <see cref="NetConfEndpointContractTests"/>.
	/// </summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Only the verdict that a scenario does not apply is looked at here; how it fails is the business of the contract tests.")]
	public async Task TheScenariosThatDoNotApply_AreThePinnedOnes()
	{
		// Arrange
		List<string> skipped = [];
		List<string> applicable = [];

		// Act
		foreach (ContractScenario<IEndpointContractHarness> scenario in EndpointContractScenarios.All)
		{
			await using NetConfContractHarness harness = new();
			try
			{
				await scenario.RunAsync(harness, TestContext.Current.CancellationToken);
				applicable.Add(scenario.Name);
			}
			catch (ContractNotApplicableException notApplicable)
			{
				skipped.Add($"{scenario.Name}: {notApplicable.Message}");
			}
			catch (Exception)
			{
				applicable.Add(scenario.Name);
			}
		}

		// Assert
		Assert.Equal(_notApplicable.Order(StringComparer.Ordinal), skipped.Order(StringComparer.Ordinal));
		Assert.Equal(EndpointContractScenarios.All.Count - _notApplicable.Length, applicable.Count);
	}
}
