// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

using GoldBull.Workflow.Attributes;

namespace GoldBull.Workflow.Steps.Webhook;

/// <summary>The input of <c>Webhook/Send</c>.</summary>
/// <param name="Connection">The name of an <c>http</c> connection.</param>
/// <param name="Path">The path below the address of the connection, which may hold a query. A full address is refused.</param>
/// <param name="Body">The JSON body.</param>
/// <param name="MessageId">
/// The identifier of the message, which stays the same when the send is repeated, such as one made with <c>context.NewGuid()</c>.
/// With <see cref="WebhookSigning.StandardWebhooks"/> it holds no full stop.
/// </param>
/// <param name="EventType">
/// The type of the event, or <see langword="null"/> for none. With <see cref="WebhookSigning.GitHub"/> it is sent as <c>X-GitHub-Event</c>,
/// else as the <c>type</c> member of the body, which then has to be an object without another <c>type</c>.
/// </param>
/// <param name="Headers">Further request headers. A credential and a header of the signature are refused.</param>
/// <param name="Signing">How the request is signed.</param>
public sealed record WebhookSendRequestV1(
	[ConnectionName("http")] string Connection,
	string Path,
	JsonNode Body,
	string MessageId,
	string? EventType = null,
	IReadOnlyDictionary<string, string>? Headers = null,
	WebhookSigning Signing = WebhookSigning.StandardWebhooks) : BaseInput;
