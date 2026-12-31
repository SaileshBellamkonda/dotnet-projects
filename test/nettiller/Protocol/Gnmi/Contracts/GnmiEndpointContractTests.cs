// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the tests run the experimental endpoint contract

namespace GoldBull.NetTiller.Protocol.Gnmi.Contracts;

/// <summary>
/// The endpoint contract for gNMI. A scenario marked <c>Category=Pending</c> applies and does not pass yet, and loses the mark when it does; the scenarios without an override do not apply.
/// </summary>
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The base class disposes the harness of each scenario.")]
public sealed class GnmiEndpointContractTests : EndpointContractTests
{
	protected override async ValueTask<IEndpointContractHarness> CreateHarnessAsync() => await GnmiContractHarness.StartAsync(TestContext.Current.CancellationToken);

	/// <inheritdoc/>
	[Trait("Category", "Pending")]
	public override Task Open_OnAFreeDevice_TakesOneSlotOfItsGroup() => base.Open_OnAFreeDevice_TakesOneSlotOfItsGroup();

	/// <inheritdoc/>
	[Trait("Category", "Pending")]
	public override Task Open_WhenTheGroupIsFull_WaitsThenFailsWithDeviceBusy() => base.Open_WhenTheGroupIsFull_WaitsThenFailsWithDeviceBusy();

	/// <inheritdoc/>
	[Trait("Category", "Pending")]
	public override Task Dispose_ReleasesTheSlot_AndNeverThrows() => base.Dispose_ReleasesTheSlot_AndNeverThrows();

	/// <inheritdoc/>
	[Trait("Category", "Pending")]
	public override Task LostLease_CancelsInFlightOperations() => base.LostLease_CancelsInFlightOperations();

	/// <inheritdoc/>
	[Trait("Category", "Pending")]
	public override Task TwoProtocolsOfOneDevice_DoNotShareACapacity_UnlessTheGroupSaysSo() => base.TwoProtocolsOfOneDevice_DoNotShareACapacity_UnlessTheGroupSaysSo();

	/// <inheritdoc/>
	[Trait("Category", "Pending")]
	public override Task Reuse_ReusesTheConnection_ForTheSameCredential() => base.Reuse_ReusesTheConnection_ForTheSameCredential();

	/// <inheritdoc/>
	[Trait("Category", "Pending")]
	public override Task Reuse_NeverForAnotherCredential() => base.Reuse_NeverForAnotherCredential();

	/// <inheritdoc/>
	[Trait("Category", "Pending")]
	public override Task ConnectionGuard_Refusal_StopsBeforeAnyByteIsSent() => base.ConnectionGuard_Refusal_StopsBeforeAnyByteIsSent();

	/// <inheritdoc/>
	[Trait("Category", "Pending")]
	public override Task PolicyDeny_StopsBeforeAnyByteIsSent() => base.PolicyDeny_StopsBeforeAnyByteIsSent();

	/// <inheritdoc/>
	[Trait("Category", "Pending")]
	public override Task ApprovalRequired_WithoutAHook_IsRefused() => base.ApprovalRequired_WithoutAHook_IsRefused();

	/// <inheritdoc/>
	[Trait("Category", "Pending")]
	public override Task ApprovalRequired_WithAHookThatApproves_Proceeds() => base.ApprovalRequired_WithAHookThatApproves_Proceeds();

	/// <inheritdoc/>
	[Trait("Category", "Pending")]
	public override Task WriteGate_Deny_StopsBeforeAnyByteIsSent() => base.WriteGate_Deny_StopsBeforeAnyByteIsSent();

	/// <inheritdoc/>
	[Trait("Category", "Pending")]
	public override Task WriteGate_IsAskedOncePerOperation_WithAllIntents() => base.WriteGate_IsAskedOncePerOperation_WithAllIntents();

	/// <inheritdoc/>
	[Trait("Category", "Pending")]
	public override Task DryRun_ReturnsPlannedText_AndTouchesNothing() => base.DryRun_ReturnsPlannedText_AndTouchesNothing();

	/// <inheritdoc/>
	[Trait("Category", "Pending")]
	public override Task ReadOperation_IsPolicyChecked_OnItsSummary() => base.ReadOperation_IsPolicyChecked_OnItsSummary();

	/// <inheritdoc/>
	[Trait("Category", "Pending")]
	public override Task Audit_RecordsStartedThenSucceeded_WithProtocolOperationAndAccess() => base.Audit_RecordsStartedThenSucceeded_WithProtocolOperationAndAccess();

	/// <inheritdoc/>
	[Trait("Category", "Pending")]
	public override Task Audit_FailClosed_RefusesWhenTheSinkFails() => base.Audit_FailClosed_RefusesWhenTheSinkFails();

	/// <inheritdoc/>
	[Trait("Category", "Pending")]
	public override Task Audit_NeverContainsPayloadOrSecrets() => base.Audit_NeverContainsPayloadOrSecrets();

	/// <inheritdoc/>
	[Trait("Category", "Pending")]
	public override Task Span_HasTheCatalogAttributes_AndOnlyTheirClosedValues() => base.Span_HasTheCatalogAttributes_AndOnlyTheirClosedValues();

	/// <inheritdoc/>
	[Trait("Category", "Pending")]
	public override Task Metrics_UseOnlyCatalogTags() => base.Metrics_UseOnlyCatalogTags();

	/// <inheritdoc/>
	[Trait("Category", "Pending")]
	public override Task Operation_FeedsHealthCounters() => base.Operation_FeedsHealthCounters();

	/// <inheritdoc/>
	[Trait("Category", "Pending")]
	public override Task Failure_Classification_MatchesTheKindsOfTheException() => base.Failure_Classification_MatchesTheKindsOfTheException();

	/// <inheritdoc/>
	[Trait("Category", "Pending")]
	public override Task FailureAfterTheFirstWriteByte_HasUnknownImpact() => base.FailureAfterTheFirstWriteByte_HasUnknownImpact();

	/// <inheritdoc/>
	[Trait("Category", "Pending")]
	public override Task AuthorizationDenied_DoesNotCountTowardLockout() => base.AuthorizationDenied_DoesNotCountTowardLockout();

	/// <inheritdoc/>
	[Trait("Category", "Pending")]
	public override Task Probe_FailOpenOnLeaseStoreFailure_ReturnsResult() => base.Probe_FailOpenOnLeaseStoreFailure_ReturnsResult();

	/// <inheritdoc/>
	[Trait("Category", "Pending")]
	public override Task Cancel_DuringWork_ReturnsWithinTheBound() => base.Cancel_DuringWork_ReturnsWithinTheBound();

	/// <inheritdoc/>
	[Trait("Category", "Pending")]
	public override Task Secrets_NeverAppearInAnySink() => base.Secrets_NeverAppearInAnySink();

	/// <inheritdoc/>
	[Trait("Category", "Pending")]
	public override Task RedactCommandOutput_RefusesAnEndpointWithoutPayloadRedaction() => base.RedactCommandOutput_RefusesAnEndpointWithoutPayloadRedaction();

	/// <inheritdoc/>
	[Trait("Category", "Pending")]
	public override Task Transcript_RecordsRpcKindSchema2_WithCorrelation_AndRedactedBodies() => base.Transcript_RecordsRpcKindSchema2_WithCorrelation_AndRedactedBodies();

	/// <inheritdoc/>
	[Trait("Category", "Pending")]
	public override Task Transcript_WithoutRedaction_RecordsEnvelopeOnly() => base.Transcript_WithoutRedaction_RecordsEnvelopeOnly();

	/// <inheritdoc/>
	[Trait("Category", "Pending")]
	public override Task StatelessProtocol_GuardsEveryOperation() => base.StatelessProtocol_GuardsEveryOperation();

	/// <inheritdoc/>
	[Trait("Category", "Pending")]
	public override Task DangerousOperation_IsDeniedWhenDenyListsAreInstalled() => base.DangerousOperation_IsDeniedWhenDenyListsAreInstalled();
}
