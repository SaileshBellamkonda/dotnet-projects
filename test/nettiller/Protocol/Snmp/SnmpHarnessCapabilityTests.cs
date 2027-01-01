// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the tests run the experimental endpoint contract

namespace GoldBull.NetTiller.Protocol.Snmp;

/// <summary>
/// Pins the scenarios of the endpoint contract that do not apply to SNMP, so that none is skipped unnoticed.
/// </summary>
public sealed class SnmpHarnessCapabilityTests
{
	private const string NO_CONNECTION = "The protocol keeps no connection.";

	private const string NO_STREAMS = "The harness declares no streams.";

	[Fact]
	public async Task Scenarios_ThatDoNotApply_AreTheListedOnes_EachWithItsReason()
	{
		Dictionary<string, string> expected = new(StringComparer.Ordinal)
		{
			["LostLease_CancelsInFlightOperations"] = "The harness cannot cut a lease.",
			["Reuse_ReusesTheConnection_ForTheSameCredential"] = NO_CONNECTION,
			["Reuse_NeverForAnotherCredential"] = NO_CONNECTION,
			["CircuitBreaker_IsPerProtocol"] = "The harness builds no runner with the circuit breaker.",
			["Lockout_IsSharedAcrossProtocolsForTheSameCredential"] = "The harness builds no runner with the lockout guard.",
			["UnknownAccess_IsTreatedAsAWrite_ByTheShippedPolicyEngine"] = "The harness builds no policy engine.",
			["DangerousOperation_IsDeniedWhenDenyListsAreInstalled"] = "The harness builds no runner with the deny lists.",
			["Stream_IsRefusedAtOpen_ByPolicy"] = NO_STREAMS,
			["Stream_OverflowFails_ByDefault"] = NO_STREAMS,
			["Stream_DisposeEndsAudit"] = NO_STREAMS,
			["LostLease_CancelsInFlightOperationsAndStreams"] = NO_STREAMS,
			["Stream_UsesItsOwnPoolGroup"] = NO_STREAMS,
			["Stream_FeedsMetrics"] = NO_STREAMS,
			["Stream_Cancellation_ReturnsWithinTheBound"] = NO_STREAMS,
		};
		Dictionary<string, string> skipped = new(StringComparer.Ordinal);

		foreach (ContractScenario<IEndpointContractHarness> scenario in EndpointContractScenarios.All)
		{
			await using SnmpContractHarness harness = new();

			// Only whether it applies matters here: how an applicable one ends is for SnmpEndpointContractTests.
			if (await Record.ExceptionAsync(() => scenario.RunAsync(harness, TestContext.Current.CancellationToken)) is ContractNotApplicableException notApplicable)
			{
				skipped.Add(scenario.Name, notApplicable.Message);
			}
		}

		Assert.Equal(expected, skipped);
	}
}
