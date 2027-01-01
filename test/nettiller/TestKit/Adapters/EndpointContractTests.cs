// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the tests run the experimental endpoint contract

namespace GoldBull.NetTiller.TestKit.Adapters;

/// <summary>
/// The xunit entry points of <see cref="EndpointContractScenarios"/>. A protocol's test project derives from this class and supplies its harness; it overrides a fact to give it a trait.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public abstract class EndpointContractTests
{
	/// <summary>Creates a harness for one scenario.</summary>
	/// <returns>The harness.</returns>
	protected abstract ValueTask<IEndpointContractHarness> CreateHarnessAsync();

	[Fact]
	public virtual Task Open_OnAFreeDevice_TakesOneSlotOfItsGroup() => RunAsync(nameof(Open_OnAFreeDevice_TakesOneSlotOfItsGroup));

	[Fact]
	public virtual Task Open_WhenTheGroupIsFull_WaitsThenFailsWithDeviceBusy() => RunAsync(nameof(Open_WhenTheGroupIsFull_WaitsThenFailsWithDeviceBusy));

	[Fact]
	public virtual Task Dispose_ReleasesTheSlot_AndNeverThrows() => RunAsync(nameof(Dispose_ReleasesTheSlot_AndNeverThrows));

	[Fact]
	public virtual Task LostLease_CancelsInFlightOperations() => RunAsync(nameof(LostLease_CancelsInFlightOperations));

	[Fact]
	public virtual Task TwoProtocolsOfOneDevice_DoNotShareACapacity_UnlessTheGroupSaysSo() => RunAsync(nameof(TwoProtocolsOfOneDevice_DoNotShareACapacity_UnlessTheGroupSaysSo));

	[Fact]
	public virtual Task Reuse_ReusesTheConnection_ForTheSameCredential() => RunAsync(nameof(Reuse_ReusesTheConnection_ForTheSameCredential));

	[Fact]
	public virtual Task Reuse_NeverForAnotherCredential() => RunAsync(nameof(Reuse_NeverForAnotherCredential));

	[Fact]
	public virtual Task ConnectionGuard_Refusal_StopsBeforeAnyByteIsSent() => RunAsync(nameof(ConnectionGuard_Refusal_StopsBeforeAnyByteIsSent));

	[Fact]
	public virtual Task PolicyDeny_StopsBeforeAnyByteIsSent() => RunAsync(nameof(PolicyDeny_StopsBeforeAnyByteIsSent));

	[Fact]
	public virtual Task ApprovalRequired_WithoutAHook_IsRefused() => RunAsync(nameof(ApprovalRequired_WithoutAHook_IsRefused));

	[Fact]
	public virtual Task ApprovalRequired_WithAHookThatApproves_Proceeds() => RunAsync(nameof(ApprovalRequired_WithAHookThatApproves_Proceeds));

	[Fact]
	public virtual Task WriteGate_Deny_StopsBeforeAnyByteIsSent() => RunAsync(nameof(WriteGate_Deny_StopsBeforeAnyByteIsSent));

	[Fact]
	public virtual Task WriteGate_IsAskedOncePerOperation_WithAllIntents() => RunAsync(nameof(WriteGate_IsAskedOncePerOperation_WithAllIntents));

	[Fact]
	public virtual Task DryRun_ReturnsPlannedText_AndTouchesNothing() => RunAsync(nameof(DryRun_ReturnsPlannedText_AndTouchesNothing));

	[Fact]
	public virtual Task ReadOperation_IsPolicyChecked_OnItsSummary() => RunAsync(nameof(ReadOperation_IsPolicyChecked_OnItsSummary));

	[Fact]
	public virtual Task Audit_RecordsStartedThenSucceeded_WithProtocolOperationAndAccess() => RunAsync(nameof(Audit_RecordsStartedThenSucceeded_WithProtocolOperationAndAccess));

	[Fact]
	public virtual Task Audit_FailClosed_RefusesWhenTheSinkFails() => RunAsync(nameof(Audit_FailClosed_RefusesWhenTheSinkFails));

	[Fact]
	public virtual Task Audit_NeverContainsPayloadOrSecrets() => RunAsync(nameof(Audit_NeverContainsPayloadOrSecrets));

	[Fact]
	public virtual Task Span_HasTheCatalogAttributes_AndOnlyTheirClosedValues() => RunAsync(nameof(Span_HasTheCatalogAttributes_AndOnlyTheirClosedValues));

	[Fact]
	public virtual Task Metrics_UseOnlyCatalogTags() => RunAsync(nameof(Metrics_UseOnlyCatalogTags));

	[Fact]
	public virtual Task Operation_FeedsHealthCounters() => RunAsync(nameof(Operation_FeedsHealthCounters));

	[Fact]
	public virtual Task Failure_Classification_MatchesTheKindsOfTheException() => RunAsync(nameof(Failure_Classification_MatchesTheKindsOfTheException));

	[Fact]
	public virtual Task FailureAfterTheFirstWriteByte_HasUnknownImpact() => RunAsync(nameof(FailureAfterTheFirstWriteByte_HasUnknownImpact));

	[Fact]
	public virtual Task AuthorizationDenied_DoesNotCountTowardLockout() => RunAsync(nameof(AuthorizationDenied_DoesNotCountTowardLockout));

	[Fact]
	public virtual Task Probe_FailOpenOnLeaseStoreFailure_ReturnsResult() => RunAsync(nameof(Probe_FailOpenOnLeaseStoreFailure_ReturnsResult));

	[Fact]
	public virtual Task Cancel_DuringWork_ReturnsWithinTheBound() => RunAsync(nameof(Cancel_DuringWork_ReturnsWithinTheBound));

	[Fact]
	public virtual Task Secrets_NeverAppearInAnySink() => RunAsync(nameof(Secrets_NeverAppearInAnySink));

	[Fact]
	public virtual Task RedactCommandOutput_RefusesAnEndpointWithoutPayloadRedaction() => RunAsync(nameof(RedactCommandOutput_RefusesAnEndpointWithoutPayloadRedaction));

	[Fact]
	public virtual Task Transcript_RecordsRpcKindSchema2_WithCorrelation_AndRedactedBodies() => RunAsync(nameof(Transcript_RecordsRpcKindSchema2_WithCorrelation_AndRedactedBodies));

	[Fact]
	public virtual Task Transcript_WithoutRedaction_RecordsEnvelopeOnly() => RunAsync(nameof(Transcript_WithoutRedaction_RecordsEnvelopeOnly));

	/// <summary>A circuit opened by one protocol does not refuse another.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public virtual Task CircuitBreaker_IsPerProtocol() => RunAsync(nameof(CircuitBreaker_IsPerProtocol));

	/// <summary>A locked out credential is locked out for every protocol.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public virtual Task Lockout_IsSharedAcrossProtocolsForTheSameCredential() => RunAsync(nameof(Lockout_IsSharedAcrossProtocolsForTheSameCredential));

	/// <summary>A protocol that guards every operation asks the guards before each one.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public virtual Task StatelessProtocol_GuardsEveryOperation() => RunAsync(nameof(StatelessProtocol_GuardsEveryOperation));

	/// <summary>The shipped policy engine judges a call without an access as a write.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public virtual Task UnknownAccess_IsTreatedAsAWrite_ByTheShippedPolicyEngine() => RunAsync(nameof(UnknownAccess_IsTreatedAsAWrite_ByTheShippedPolicyEngine));

	/// <summary>A dangerous operation is refused when the deny lists are installed.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public virtual Task DangerousOperation_IsDeniedWhenDenyListsAreInstalled() => RunAsync(nameof(DangerousOperation_IsDeniedWhenDenyListsAreInstalled));

	/// <summary>A stream that the policy or the approval path refuses is not started. Skipped for a harness without streams.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public virtual Task Stream_IsRefusedAtOpen_ByPolicy() => RunAsync(nameof(Stream_IsRefusedAtOpen_ByPolicy));

	/// <summary>A stream whose consumer does not read fails with the output limit. Skipped for a harness without streams.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public virtual Task Stream_OverflowFails_ByDefault() => RunAsync(nameof(Stream_OverflowFails_ByDefault));

	/// <summary>A stream is audited when it starts and once when it ends. Skipped for a harness without streams.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public virtual Task Stream_DisposeEndsAudit() => RunAsync(nameof(Stream_DisposeEndsAudit));

	/// <summary>A lost lease ends the operations and the streams on it. Skipped for a harness without streams.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public virtual Task LostLease_CancelsInFlightOperationsAndStreams() => RunAsync(nameof(LostLease_CancelsInFlightOperationsAndStreams));

	/// <summary>A stream holds the slot of its own pool group only. Skipped for a harness without streams.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public virtual Task Stream_UsesItsOwnPoolGroup() => RunAsync(nameof(Stream_UsesItsOwnPoolGroup));

	/// <summary>An open stream and its delivered events are counted. Skipped for a harness without streams.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public virtual Task Stream_FeedsMetrics() => RunAsync(nameof(Stream_FeedsMetrics));

	/// <summary>A canceled stream ends at once. Skipped for a harness without streams.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public virtual Task Stream_Cancellation_ReturnsWithinTheBound() => RunAsync(nameof(Stream_Cancellation_ReturnsWithinTheBound));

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
