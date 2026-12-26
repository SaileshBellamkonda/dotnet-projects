// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Http;

namespace GoldBull.Workflow.Api.Webhooks;

/// <summary>The <c>v1</c> signatures of Stripe over the timestamp and the body.</summary>
internal sealed class StripeWebhookSignatureScheme : IWorkflowWebhookSignatureScheme
{
	/// <summary>The value of <c>Scheme</c> that selects this scheme.</summary>
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores",
		Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
	internal const string SCHEME_NAME = "Stripe";

	/// <inheritdoc />
	public string Name => SCHEME_NAME;

	/// <inheritdoc />
	public IReadOnlyList<string> SecretHeaders { get; } = ["Stripe-Signature"];

	/// <inheritdoc />
	public string? GetEventType(IHeaderDictionary headers, JsonNode? body) => WebhookSignatures.ReadType(body);

	/// <inheritdoc />
	public WorkflowWebhookVerification Verify(WorkflowWebhookRequest request)
	{
		ArgumentNullException.ThrowIfNull(request);

		if (!WebhookSignatures.TryGetSingle(request.Headers, "Stripe-Signature", out string? header))
		{
			return WorkflowWebhookVerification.Refused;
		}

		string? timestamp = null;
		List<string> signatures = [];
		foreach (string part in header.Split(','))
		{
			if (part.StartsWith("t=", StringComparison.Ordinal))
			{
				if (timestamp is not null)
				{
					return WorkflowWebhookVerification.Refused;
				}

				timestamp = part[2..];
			}
			else if (part.StartsWith("v1=", StringComparison.Ordinal))
			{
				signatures.Add(part[3..]);
			}
		}

		if (timestamp is null || !WebhookSignatures.IsFresh(timestamp, request))
		{
			return WorkflowWebhookVerification.Refused;
		}

		byte[] content = WebhookSignatures.Compose($"{timestamp}.", request.Body);
		return WebhookSignatures.Matches(request.Secrets, content, signatures)
			? WorkflowWebhookVerification.Verified(content)
			: WorkflowWebhookVerification.Refused;
	}
}
