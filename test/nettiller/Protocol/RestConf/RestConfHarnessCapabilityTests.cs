// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// Pins the scenarios of the endpoint contract that do not apply to RESTCONF, with their reasons, so that no scenario is skipped without a change of this file.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RestConfHarnessCapabilityTests
{
	private static readonly string[] _notApplicable =
	[
		"LostLease_CancelsInFlightOperations: The harness cannot cut a lease.",
		"Reuse_ReusesTheConnection_ForTheSameCredential: The protocol keeps no connection.",
		"Reuse_NeverForAnotherCredential: The protocol keeps no connection.",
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

	private static readonly string[] _throughTheClient =
	[
		"PolicyDeny_StopsBeforeAnyByteIsSent",
		"ApprovalRequired_WithoutAHook_IsRefused",
		"ApprovalRequired_WithAHookThatApproves_Proceeds",
		"WriteGate_Deny_StopsBeforeAnyByteIsSent",
		"DryRun_ReturnsPlannedText_AndTouchesNothing",
		"ReadOperation_IsPolicyChecked_OnItsSummary",
		"Audit_RecordsStartedThenSucceeded_WithProtocolOperationAndAccess",
		"Audit_FailClosed_RefusesWhenTheSinkFails",
		"Audit_NeverContainsPayloadOrSecrets",
		"Span_HasTheCatalogAttributes_AndOnlyTheirClosedValues",
		"Metrics_UseOnlyCatalogTags",
		"Operation_FeedsHealthCounters",

		// Opens and probes of the client's own request.
		"Open_OnAFreeDevice_TakesOneSlotOfItsGroup",
		"Open_WhenTheGroupIsFull_WaitsThenFailsWithDeviceBusy",
		"Dispose_ReleasesTheSlot_AndNeverThrows",
		"TwoProtocolsOfOneDevice_DoNotShareACapacity_UnlessTheGroupSaysSo",
		"ConnectionGuard_Refusal_StopsBeforeAnyByteIsSent",
		"Cancel_DuringWork_ReturnsWithinTheBound",
		"Probe_FailOpenOnLeaseStoreFailure_ReturnsResult",
	];

	/// <summary>
	/// Verifies which scenarios are made by a call of the client, so that none goes back to the work of the harness without a change of this file.
	/// </summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	public async Task TheScenariosThatCallTheClient_AreThePinnedOnes()
	{
		// Arrange
		List<string> called = [];

		// Act
		foreach (ContractScenario<IEndpointContractHarness> scenario in EndpointContractScenarios.All.Where(scenario => !_notApplicable.Any(skipped => skipped.StartsWith($"{scenario.Name}:", StringComparison.Ordinal))))
		{
			await using RestConfContractHarness harness = new();
			await scenario.RunAsync(harness, TestContext.Current.CancellationToken);
			if (harness.ClientCalls > 0)
			{
				called.Add(scenario.Name);
			}
		}

		// Assert
		Assert.Equal(_throughTheClient.Order(StringComparer.Ordinal), called.Order(StringComparer.Ordinal));
	}

	/// <summary>
	/// Verifies which scenarios report themselves as not applicable. A scenario says so before it does anything, so every other outcome is left to <see cref="RestConfEndpointContractTests"/>.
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
			await using RestConfContractHarness harness = new();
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
