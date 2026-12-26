// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Http;

namespace GoldBull.Workflow.Api.Webhooks;

/// <summary>The <c>v1</c> signatures of Stripe over the timestamp and the body.</summary>
internal sealed class StripeWebhookSignatureScheme : IWorkflowWebhookSignatureScheme, IWebhookSecretRule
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
	public bool CheckHeaders(WorkflowWebhookRequest request)
	{
		ArgumentNullException.ThrowIfNull(request);

		return TryReadHeaders(request, out _, out _);
	}

	/// <inheritdoc />
	/// <remarks>A retry is signed with its own time, so the delivery is named by the event <c>id</c> of the body.</remarks>
	public WorkflowWebhookVerification Verify(WorkflowWebhookRequest request)
	{
		ArgumentNullException.ThrowIfNull(request);

		if (!TryReadHeaders(request, out string? timestamp, out List<string>? signatures))
		{
			return WorkflowWebhookVerification.Refused;
		}

		byte[] content = WebhookSignatures.Compose($"{timestamp}.", request.Body);
		return WebhookSignatures.Matches(request.Secrets, content, signatures)
			? WorkflowWebhookVerification.Verified(WebhookSignatures.IdentifyByMember(request.Body, "id"))
			: WorkflowWebhookVerification.Refused;
	}

	private static bool TryReadHeaders(WorkflowWebhookRequest request, [NotNullWhen(true)] out string? timestamp, [NotNullWhen(true)] out List<string>? signatures)
	{
		timestamp = null;
		signatures = null;
		if (!WebhookSignatures.TryGetSingle(request.Headers, "Stripe-Signature", out string? header))
		{
			return false;
		}

		List<string> found = [];
		foreach (string part in header.Split(','))
		{
			if (part.StartsWith("t=", StringComparison.Ordinal))
			{
				if (timestamp is not null)
				{
					return false;
				}

				timestamp = part[2..];
			}
			else if (part.StartsWith("v1=", StringComparison.Ordinal))
			{
				found.Add(part[3..]);
			}
		}

		signatures = found;
		return timestamp is not null && found.Count > 0 && WebhookSignatures.IsFresh(timestamp, request);
	}
}
