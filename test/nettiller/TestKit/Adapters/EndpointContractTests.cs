// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the adapter runs the experimental endpoint contract

namespace GoldBull.NetTiller.TestKit.Adapters;

/// <summary>
/// The xunit entry points of <see cref="EndpointContractScenarios"/>. A protocol's test project derives from this class and supplies its harness.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public abstract class EndpointContractTests
{
	/// <summary>Creates a harness for one scenario.</summary>
	/// <returns>The harness.</returns>
	protected abstract ValueTask<IEndpointContractHarness> CreateHarnessAsync();

	[Fact]
	public Task Open_OnAFreeDevice_TakesOneSlotOfItsGroup() => RunAsync(nameof(Open_OnAFreeDevice_TakesOneSlotOfItsGroup));

	[Fact]
	public Task Open_WhenTheGroupIsFull_WaitsThenFailsWithDeviceBusy() => RunAsync(nameof(Open_WhenTheGroupIsFull_WaitsThenFailsWithDeviceBusy));

	[Fact]
	public Task Dispose_ReleasesTheSlot_AndNeverThrows() => RunAsync(nameof(Dispose_ReleasesTheSlot_AndNeverThrows));

	[Fact]
	public Task LostLease_CancelsInFlightOperations() => RunAsync(nameof(LostLease_CancelsInFlightOperations));

	[Fact]
	public Task TwoProtocolsOfOneDevice_DoNotShareACapacity_UnlessTheGroupSaysSo() => RunAsync(nameof(TwoProtocolsOfOneDevice_DoNotShareACapacity_UnlessTheGroupSaysSo));

	[Fact]
	public Task Reuse_ReusesTheConnection_ForTheSameCredential() => RunAsync(nameof(Reuse_ReusesTheConnection_ForTheSameCredential));

	[Fact]
	public Task Reuse_NeverForAnotherCredential() => RunAsync(nameof(Reuse_NeverForAnotherCredential));

	[Fact]
	public Task ConnectionGuard_Refusal_StopsBeforeAnyByteIsSent() => RunAsync(nameof(ConnectionGuard_Refusal_StopsBeforeAnyByteIsSent));

	[Fact]
	public Task PolicyDeny_StopsBeforeAnyByteIsSent() => RunAsync(nameof(PolicyDeny_StopsBeforeAnyByteIsSent));

	[Fact]
	public Task ApprovalRequired_WithoutAHook_IsRefused() => RunAsync(nameof(ApprovalRequired_WithoutAHook_IsRefused));

	[Fact]
	public Task ApprovalRequired_WithAHookThatApproves_Proceeds() => RunAsync(nameof(ApprovalRequired_WithAHookThatApproves_Proceeds));

	[Fact]
	public Task WriteGate_Deny_StopsBeforeAnyByteIsSent() => RunAsync(nameof(WriteGate_Deny_StopsBeforeAnyByteIsSent));

	[Fact]
	public Task WriteGate_IsAskedOncePerOperation_WithAllIntents() => RunAsync(nameof(WriteGate_IsAskedOncePerOperation_WithAllIntents));

	[Fact]
	public Task DryRun_ReturnsPlannedText_AndTouchesNothing() => RunAsync(nameof(DryRun_ReturnsPlannedText_AndTouchesNothing));

	[Fact]
	public Task ReadOperation_IsPolicyChecked_OnItsSummary() => RunAsync(nameof(ReadOperation_IsPolicyChecked_OnItsSummary));

	[Fact]
	public Task Audit_RecordsStartedThenSucceeded_WithProtocolOperationAndAccess() => RunAsync(nameof(Audit_RecordsStartedThenSucceeded_WithProtocolOperationAndAccess));

	[Fact]
	public Task Audit_FailClosed_RefusesWhenTheSinkFails() => RunAsync(nameof(Audit_FailClosed_RefusesWhenTheSinkFails));

	[Fact]
	public Task Audit_NeverContainsPayloadOrSecrets() => RunAsync(nameof(Audit_NeverContainsPayloadOrSecrets));

	[Fact]
	public Task Span_HasTheCatalogAttributes_AndOnlyTheirClosedValues() => RunAsync(nameof(Span_HasTheCatalogAttributes_AndOnlyTheirClosedValues));

	[Fact]
	public Task Metrics_UseOnlyCatalogTags() => RunAsync(nameof(Metrics_UseOnlyCatalogTags));

	[Fact]
	public Task Operation_FeedsHealthCounters() => RunAsync(nameof(Operation_FeedsHealthCounters));

	[Fact]
	public Task Failure_Classification_MatchesTheKindsOfTheException() => RunAsync(nameof(Failure_Classification_MatchesTheKindsOfTheException));

	[Fact]
	public Task FailureAfterTheFirstWriteByte_HasUnknownImpact() => RunAsync(nameof(FailureAfterTheFirstWriteByte_HasUnknownImpact));

	[Fact]
	public Task AuthorizationDenied_DoesNotCountTowardLockout() => RunAsync(nameof(AuthorizationDenied_DoesNotCountTowardLockout));

	[Fact]
	public Task Probe_FailOpenOnLeaseStoreFailure_ReturnsResult() => RunAsync(nameof(Probe_FailOpenOnLeaseStoreFailure_ReturnsResult));

	[Fact]
	public Task Cancel_DuringWork_ReturnsWithinTheBound() => RunAsync(nameof(Cancel_DuringWork_ReturnsWithinTheBound));

	[Fact]
	public Task Secrets_NeverAppearInAnySink() => RunAsync(nameof(Secrets_NeverAppearInAnySink));

	[Fact]
	public Task RedactCommandOutput_RefusesAnEndpointWithoutPayloadRedaction() => RunAsync(nameof(RedactCommandOutput_RefusesAnEndpointWithoutPayloadRedaction));

	[Fact]
	public Task Transcript_RecordsRpcKindSchema2_WithCorrelation_AndRedactedBodies() => RunAsync(nameof(Transcript_RecordsRpcKindSchema2_WithCorrelation_AndRedactedBodies));

	[Fact]
	public Task Transcript_WithoutRedaction_RecordsEnvelopeOnly() => RunAsync(nameof(Transcript_WithoutRedaction_RecordsEnvelopeOnly));

	/// <summary>A circuit opened by one protocol does not refuse another.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task CircuitBreaker_IsPerProtocol() => RunAsync(nameof(CircuitBreaker_IsPerProtocol));

	/// <summary>A locked out credential is locked out for every protocol.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Lockout_IsSharedAcrossProtocolsForTheSameCredential() => RunAsync(nameof(Lockout_IsSharedAcrossProtocolsForTheSameCredential));

	/// <summary>A protocol that guards every operation asks the guards before each one.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task StatelessProtocol_GuardsEveryOperation() => RunAsync(nameof(StatelessProtocol_GuardsEveryOperation));

	/// <summary>The shipped policy engine judges a call without an access as a write.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task UnknownAccess_IsTreatedAsAWrite_ByTheShippedPolicyEngine() => RunAsync(nameof(UnknownAccess_IsTreatedAsAWrite_ByTheShippedPolicyEngine));

	/// <summary>A dangerous operation is refused when the deny lists are installed.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task DangerousOperation_IsDeniedWhenDenyListsAreInstalled() => RunAsync(nameof(DangerousOperation_IsDeniedWhenDenyListsAreInstalled));

	private async Task RunAsync(string name)
	{
		ContractScenario<IEndpointContractHarness> scenario = EndpointContractScenarios.Find(name);
		await using IEndpointContractHarness harness = await CreateHarnessAsync();

		try
		{
			await scenario.RunAsync(harness, TestContext.Current.CancellationToken);
		}
		catch (ContractNotApplicableException notApplicable)
		{
			Assert.Skip(notApplicable.Message);
		}
	}
}
