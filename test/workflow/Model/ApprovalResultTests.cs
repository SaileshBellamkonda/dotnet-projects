// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow;

/// <summary>
/// Proves <see cref="ApprovalResult"/> refuses a denial without a reason, however it is built, and that a default
/// <see cref="ApprovalDecision"/> is not consent.
/// </summary>
public sealed class ApprovalResultTests
{
	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("   ")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Constructor_DenyWithoutAReason_Throws(string? reason)
		=> Assert.ThrowsAny<ArgumentException>(() => new ApprovalResult(ApprovalDecision.Deny, reason));

	[Theory]
	[InlineData(ApprovalDecision.Approve)]
	[InlineData(ApprovalDecision.TimeOut)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Constructor_AnythingButDeny_NeedsNoReason(ApprovalDecision decision)
	{
		ApprovalResult result = new(decision);

		Assert.Equal(decision, result.Decision);
		Assert.Null(result.Reason);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RoundTrip_AsAPayload_KeepsDecisionAndReason()
	{
		ApprovalResult denied = new(ApprovalDecision.Deny, "not today");

		string json = JsonPayloadSerializer.Default.Serialize(denied)!;

		Assert.Contains("\"decision\":\"Deny\"", json, StringComparison.Ordinal);
		Assert.Equal(denied, Assert.IsType<ApprovalResult>(JsonPayloadSerializer.Default.Deserialize(json, typeof(ApprovalResult))));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Deserialize_ADenialWithoutAReason_Throws()
		=> Assert.ThrowsAny<ArgumentException>(() => JsonPayloadSerializer.Default.Deserialize("""{"decision":"Deny"}""", typeof(ApprovalResult)));

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void DefaultDecision_IsNotConsent()
		=> Assert.Equal(ApprovalDecision.TimeOut, default(ApprovalDecision));
}
