// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Webhook;

/// <summary>The result of <c>Webhook/Send</c>.</summary>
/// <param name="StatusCode">The status code of the answer.</param>
/// <param name="MessageId">The identifier of the message that was sent.</param>
public sealed record WebhookSendResultV1(
	int StatusCode,
	string MessageId) : BaseResult;
