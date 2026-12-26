// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Http;

namespace GoldBull.Workflow.Api;

/// <summary>
/// One delivery as an <see cref="IWorkflowWebhookSignatureScheme"/> verifies it.
/// </summary>
/// <remarks>Not a record on purpose: its text form must not show the secrets.</remarks>
public sealed class WorkflowWebhookRequest
{
	/// <summary>Gets the request headers.</summary>
	public required IHeaderDictionary Headers { get; init; }

	/// <summary>Gets the address the sender called, for a scheme that signs it.</summary>
	public required Uri Url { get; init; }

	/// <summary>Gets the body exactly as received; empty for a scheme that <see cref="IWorkflowWebhookSignatureScheme.VerifiesHeadersOnly"/>.</summary>
	public ReadOnlyMemory<byte> Body { get; init; }

	/// <summary>Gets the secrets the hook accepts: the current one first, then the one being rotated out.</summary>
	/// <value>Empty in <see cref="IWorkflowWebhookSignatureScheme.CheckHeaders"/>, which runs before they are read.</value>
	public required IReadOnlyList<string> Secrets { get; init; }

	/// <summary>Gets the time of the server when the delivery arrived.</summary>
	public required DateTimeOffset ReceivedAt { get; init; }

	/// <summary>Gets the configuration of the hook.</summary>
	public required WorkflowWebhookOptions Hook { get; init; }

	/// <summary>Copies the delivery with the secrets, once its headers are judged.</summary>
	internal WorkflowWebhookRequest WithSecrets(IReadOnlyList<string> secrets)
		=> new() { Headers = Headers, Url = Url, Body = Body, Secrets = secrets, ReceivedAt = ReceivedAt, Hook = Hook };

	/// <summary>Copies the delivery with the body, once it is read.</summary>
	internal WorkflowWebhookRequest WithBody(ReadOnlyMemory<byte> body)
		=> new() { Headers = Headers, Url = Url, Body = body, Secrets = Secrets, ReceivedAt = ReceivedAt, Hook = Hook };
}
