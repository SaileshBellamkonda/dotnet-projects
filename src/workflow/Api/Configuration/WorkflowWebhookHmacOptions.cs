// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Configuration;

/// <summary>
/// The settings of the <c>HmacHeader</c> scheme, for a sender that puts an HMAC of the delivery in one header.
/// </summary>
/// <remarks>
/// Settable properties, not <c>init</c>, see <see cref="WorkflowApiOptions"/>'s remarks on the configuration binder.
/// </remarks>
public sealed class WorkflowWebhookHmacOptions
{
	/// <summary>Gets or sets the request header that carries the signature.</summary>
	/// <value>Required. It is never copied into the delivery.</value>
	public string Header { get; set; } = string.Empty;

	/// <summary>Gets or sets the hash function of the HMAC.</summary>
	/// <value>Defaults to <see cref="WorkflowWebhookHmacAlgorithm.Sha256"/>.</value>
	public WorkflowWebhookHmacAlgorithm Algorithm { get; set; } = WorkflowWebhookHmacAlgorithm.Sha256;

	/// <summary>Gets or sets how the signature is written in the header.</summary>
	/// <value>Defaults to <see cref="WorkflowWebhookHmacEncoding.Hex"/>.</value>
	public WorkflowWebhookHmacEncoding Encoding { get; set; } = WorkflowWebhookHmacEncoding.Hex;

	/// <summary>Gets or sets the text the header value starts with, before the signature.</summary>
	/// <value>Empty by default, for example <c>sha256=</c>.</value>
	public string Prefix { get; set; } = string.Empty;

	/// <summary>Gets or sets the request header that carries the time of sending in Unix seconds.</summary>
	/// <value>Required when <see cref="SignedContent"/> holds <c>{timestamp}</c>, and refused when it does not: an unsigned time protects nothing.</value>
	public string? TimestampHeader { get; set; }

	/// <summary>Gets or sets the text the sender signs.</summary>
	/// <value>
	/// Literal text, <c>{timestamp}</c> for the text of the timestamp header and exactly one <c>{body}</c> for the body bytes.
	/// Defaults to <c>{body}</c>.
	/// </value>
	public string SignedContent { get; set; } = "{body}";
}
