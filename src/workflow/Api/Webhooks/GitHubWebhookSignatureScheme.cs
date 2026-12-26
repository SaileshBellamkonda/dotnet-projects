// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Http;

namespace GoldBull.Workflow.Api.Webhooks;

/// <summary>The <c>X-Hub-Signature-256</c> signature of GitHub: <c>sha256=</c> and the HMAC-SHA256 of the body.</summary>
internal sealed class GitHubWebhookSignatureScheme : IWorkflowWebhookSignatureScheme, IWebhookSecretRule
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
	public bool CheckHeaders(WorkflowWebhookRequest request)
	{
		ArgumentNullException.ThrowIfNull(request);

		return TryReadSignature(request, out _);
	}

	/// <inheritdoc />
	public WorkflowWebhookVerification Verify(WorkflowWebhookRequest request)
	{
		ArgumentNullException.ThrowIfNull(request);

		return TryReadSignature(request, out string? signature) && WebhookSignatures.Matches(request.Secrets, request.Body.Span, [signature])
			? WorkflowWebhookVerification.Verified(request.Body)
			: WorkflowWebhookVerification.Refused;
	}

	private static bool TryReadSignature(WorkflowWebhookRequest request, [NotNullWhen(true)] out string? signature)
	{
		signature = WebhookSignatures.TryGetSingle(request.Headers, "X-Hub-Signature-256", out string? header) && header.StartsWith("sha256=", StringComparison.Ordinal)
			? header["sha256=".Length..]
			: null;
		return signature is not null;
	}
}
