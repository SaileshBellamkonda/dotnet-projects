// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Webhooks;

/// <summary>A token in <c>Authorization: Bearer</c>, for a sender that cannot sign.</summary>
internal sealed class BearerWebhookSignatureScheme : IWorkflowWebhookSignatureScheme, IWebhookSecretRule
{
	/// <summary>The value of <c>Scheme</c> that selects this scheme.</summary>
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores",
		Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
	internal const string SCHEME_NAME = "Bearer";

	/// <inheritdoc />
	public string Name => SCHEME_NAME;

	/// <inheritdoc />
	public IReadOnlyList<string> SecretHeaders { get; } = ["Authorization"];

	/// <inheritdoc />
	public bool VerifiesHeadersOnly => true;

	/// <inheritdoc />
	public string Requirement => WebhookTokens.REQUIREMENT;

	/// <inheritdoc />
	public bool Accepts(string secret) => WebhookTokens.IsLongEnough(secret);

	/// <inheritdoc />
	public bool CheckHeaders(WorkflowWebhookRequest request)
	{
		ArgumentNullException.ThrowIfNull(request);

		return WebhookTokens.TryGetAuthorization(request.Headers, "Bearer", out _);
	}

	/// <inheritdoc />
	public WorkflowWebhookVerification Verify(WorkflowWebhookRequest request)
	{
		ArgumentNullException.ThrowIfNull(request);

		return WebhookTokens.TryGetAuthorization(request.Headers, "Bearer", out string? token) && WebhookTokens.Matches(request.Secrets, token)
			? WorkflowWebhookVerification.Verified(request.Body)
			: WorkflowWebhookVerification.Refused;
	}
}
