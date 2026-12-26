// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api;

/// <summary>
/// The verdict of an <see cref="IWorkflowWebhookSignatureScheme"/> about one delivery.
/// </summary>
public sealed class WorkflowWebhookVerification
{
	private WorkflowWebhookVerification(bool isVerified, ReadOnlyMemory<byte> deliveryIdentity)
	{
		IsVerified = isVerified;
		DeliveryIdentity = deliveryIdentity;
	}

	/// <summary>Gets the verdict of a delivery that is missing, wrong or too old.</summary>
	public static WorkflowWebhookVerification Refused { get; } = new(false, ReadOnlyMemory<byte>.Empty);

	/// <summary>Gets a value indicating whether the delivery is accepted.</summary>
	public bool IsVerified { get; }

	/// <summary>Gets what names the delivery, taken from what the signature covers: the same bytes give the same delivery key.</summary>
	/// <value>
	/// A repeat and a retry of one delivery give the same bytes, so a time of sending that changes with each attempt is left out
	/// where the signed parts hold another identifier. Empty for a refused delivery, and not used for a scheme that verifies the
	/// headers only.
	/// </value>
	public ReadOnlyMemory<byte> DeliveryIdentity { get; }

	/// <summary>Accepts a delivery.</summary>
	/// <param name="deliveryIdentity">What names the delivery, never taken from an unsigned header.</param>
	/// <returns>The verdict.</returns>
	public static WorkflowWebhookVerification Verified(ReadOnlyMemory<byte> deliveryIdentity) => new(true, deliveryIdentity);
}
