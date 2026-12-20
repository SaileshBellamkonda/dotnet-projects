// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// The endpoint contract for RESTCONF. A scenario that applies is in the <c>Pending</c> category until the client passes it. The ones that do not apply are inherited without the category, are skipped with their reason, and are
/// pinned by <see cref="RestConfHarnessCapabilityTests"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The base class disposes the harness of each scenario.")]
public sealed class RestConfEndpointContractTests : EndpointContractTests
{
	protected override ValueTask<IEndpointContractHarness> CreateHarnessAsync() => ValueTask.FromResult<IEndpointContractHarness>(new RestConfContractHarness());

	[Fact]
	[Trait("Category", "Pending")]
	public override Task Open_OnAFreeDevice_TakesOneSlotOfItsGroup() => base.Open_OnAFreeDevice_TakesOneSlotOfItsGroup();

	[Fact]
	[Trait("Category", "Pending")]
	public override Task Open_WhenTheGroupIsFull_WaitsThenFailsWithDeviceBusy() => base.Open_WhenTheGroupIsFull_WaitsThenFailsWithDeviceBusy();

	[Fact]
	[Trait("Category", "Pending")]
	public override Task Dispose_ReleasesTheSlot_AndNeverThrows() => base.Dispose_ReleasesTheSlot_AndNeverThrows();

	[Fact]
	[Trait("Category", "Pending")]
	public override Task TwoProtocolsOfOneDevice_DoNotShareACapacity_UnlessTheGroupSaysSo() => base.TwoProtocolsOfOneDevice_DoNotShareACapacity_UnlessTheGroupSaysSo();

	[Fact]
	[Trait("Category", "Pending")]
	public override Task ConnectionGuard_Refusal_StopsBeforeAnyByteIsSent() => base.ConnectionGuard_Refusal_StopsBeforeAnyByteIsSent();

	[Fact]
	[Trait("Category", "Pending")]
	public override Task PolicyDeny_StopsBeforeAnyByteIsSent() => base.PolicyDeny_StopsBeforeAnyByteIsSent();

	[Fact]
	[Trait("Category", "Pending")]
	public override Task ApprovalRequired_WithoutAHook_IsRefused() => base.ApprovalRequired_WithoutAHook_IsRefused();

	[Fact]
	[Trait("Category", "Pending")]
	public override Task ApprovalRequired_WithAHookThatApproves_Proceeds() => base.ApprovalRequired_WithAHookThatApproves_Proceeds();

	[Fact]
	[Trait("Category", "Pending")]
	public override Task WriteGate_Deny_StopsBeforeAnyByteIsSent() => base.WriteGate_Deny_StopsBeforeAnyByteIsSent();

	[Fact]
	[Trait("Category", "Pending")]
	public override Task WriteGate_IsAskedOncePerOperation_WithAllIntents() => base.WriteGate_IsAskedOncePerOperation_WithAllIntents();

	[Fact]
	[Trait("Category", "Pending")]
	public override Task DryRun_ReturnsPlannedText_AndTouchesNothing() => base.DryRun_ReturnsPlannedText_AndTouchesNothing();

	[Fact]
	[Trait("Category", "Pending")]
	public override Task ReadOperation_IsPolicyChecked_OnItsSummary() => base.ReadOperation_IsPolicyChecked_OnItsSummary();

	[Fact]
	[Trait("Category", "Pending")]
	public override Task Audit_RecordsStartedThenSucceeded_WithProtocolOperationAndAccess() => base.Audit_RecordsStartedThenSucceeded_WithProtocolOperationAndAccess();

	[Fact]
	[Trait("Category", "Pending")]
	public override Task Audit_FailClosed_RefusesWhenTheSinkFails() => base.Audit_FailClosed_RefusesWhenTheSinkFails();

	[Fact]
	[Trait("Category", "Pending")]
	public override Task Audit_NeverContainsPayloadOrSecrets() => base.Audit_NeverContainsPayloadOrSecrets();

	[Fact]
	[Trait("Category", "Pending")]
	public override Task Span_HasTheCatalogAttributes_AndOnlyTheirClosedValues() => base.Span_HasTheCatalogAttributes_AndOnlyTheirClosedValues();

	[Fact]
	[Trait("Category", "Pending")]
	public override Task Metrics_UseOnlyCatalogTags() => base.Metrics_UseOnlyCatalogTags();

	[Fact]
	[Trait("Category", "Pending")]
	public override Task Operation_FeedsHealthCounters() => base.Operation_FeedsHealthCounters();

	[Fact]
	[Trait("Category", "Pending")]
	public override Task Failure_Classification_MatchesTheKindsOfTheException() => base.Failure_Classification_MatchesTheKindsOfTheException();

	[Fact]
	[Trait("Category", "Pending")]
	public override Task FailureAfterTheFirstWriteByte_HasUnknownImpact() => base.FailureAfterTheFirstWriteByte_HasUnknownImpact();

	[Fact]
	[Trait("Category", "Pending")]
	public override Task AuthorizationDenied_DoesNotCountTowardLockout() => base.AuthorizationDenied_DoesNotCountTowardLockout();

	[Fact]
	[Trait("Category", "Pending")]
	public override Task Probe_FailOpenOnLeaseStoreFailure_ReturnsResult() => base.Probe_FailOpenOnLeaseStoreFailure_ReturnsResult();

	[Fact]
	[Trait("Category", "Pending")]
	public override Task Cancel_DuringWork_ReturnsWithinTheBound() => base.Cancel_DuringWork_ReturnsWithinTheBound();

	[Fact]
	[Trait("Category", "Pending")]
	public override Task Secrets_NeverAppearInAnySink() => base.Secrets_NeverAppearInAnySink();

	[Fact]
	[Trait("Category", "Pending")]
	public override Task RedactCommandOutput_RefusesAnEndpointWithoutPayloadRedaction() => base.RedactCommandOutput_RefusesAnEndpointWithoutPayloadRedaction();

	[Fact]
	[Trait("Category", "Pending")]
	public override Task Transcript_RecordsRpcKindSchema2_WithCorrelation_AndRedactedBodies() => base.Transcript_RecordsRpcKindSchema2_WithCorrelation_AndRedactedBodies();

	[Fact]
	[Trait("Category", "Pending")]
	public override Task Transcript_WithoutRedaction_RecordsEnvelopeOnly() => base.Transcript_WithoutRedaction_RecordsEnvelopeOnly();

	[Fact]
	[Trait("Category", "Pending")]
	public override Task StatelessProtocol_GuardsEveryOperation() => base.StatelessProtocol_GuardsEveryOperation();
}
