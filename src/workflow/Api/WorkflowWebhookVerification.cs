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
	private WorkflowWebhookVerification(bool isVerified, ReadOnlyMemory<byte> signedContent)
	{
		IsVerified = isVerified;
		SignedContent = signedContent;
	}

	/// <summary>Gets the verdict of a delivery that is missing, wrong or too old.</summary>
	public static WorkflowWebhookVerification Refused { get; } = new(false, ReadOnlyMemory<byte>.Empty);

	/// <summary>Gets a value indicating whether the delivery is accepted.</summary>
	public bool IsVerified { get; }

	/// <summary>Gets the content the signature covers, which names the delivery: the same content gives the same delivery key.</summary>
	/// <value>Empty for a refused delivery, and not used for a scheme that verifies the headers only.</value>
	public ReadOnlyMemory<byte> SignedContent { get; }

	/// <summary>Accepts a delivery.</summary>
	/// <param name="signedContent">The content the signature covers, never an unsigned header.</param>
	/// <returns>The verdict.</returns>
	public static WorkflowWebhookVerification Verified(ReadOnlyMemory<byte> signedContent) => new(true, signedContent);
}
