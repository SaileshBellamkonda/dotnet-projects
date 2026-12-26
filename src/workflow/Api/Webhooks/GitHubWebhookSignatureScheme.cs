// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Http;

namespace GoldBull.Workflow.Api.Webhooks;

/// <summary>The <c>X-Hub-Signature-256</c> signature of GitHub: <c>sha256=</c> and the HMAC-SHA256 of the body.</summary>
internal sealed class GitHubWebhookSignatureScheme : IWorkflowWebhookSignatureScheme
{
	/// <summary>The value of <c>Scheme</c> that selects this scheme.</summary>
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores",
		Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
	internal const string SCHEME_NAME = "GitHub";

	/// <inheritdoc />
	public string Name => SCHEME_NAME;

	/// <inheritdoc />
	public IReadOnlyList<string> SecretHeaders { get; } = ["X-Hub-Signature-256", "X-Hub-Signature"];

	/// <inheritdoc />
	public string? GetEventType(IHeaderDictionary headers, JsonNode? body)
		=> WebhookSignatures.TryGetSingle(headers, "X-GitHub-Event", out string? eventType) ? eventType : null;

	/// <inheritdoc />
	public WorkflowWebhookVerification Verify(WorkflowWebhookRequest request)
	{
		ArgumentNullException.ThrowIfNull(request);

		if (!WebhookSignatures.TryGetSingle(request.Headers, "X-Hub-Signature-256", out string? header) || !header.StartsWith("sha256=", StringComparison.Ordinal))
		{
			return WorkflowWebhookVerification.Refused;
		}

		return WebhookSignatures.Matches(request.Secrets, request.Body.Span, [header["sha256=".Length..]])
			? WorkflowWebhookVerification.Verified(request.Body)
			: WorkflowWebhookVerification.Refused;
	}
}
