// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.ServiceBus;

/// <summary>A message for <c>ServiceBus/Send</c>.</summary>
/// <param name="Connection">The name of a connection of type <c>servicebus</c>.</param>
/// <param name="Destination">The queue or topic.</param>
/// <param name="Body">The body, sent as UTF-8 text.</param>
/// <param name="MessageId">The id of the message, sent as <c>MessageId</c>. A workflow passes <c>context.NewGuid()</c>, so a retry sends the same id.</param>
/// <param name="ContentType">The content type, or <see langword="null"/> to send none.</param>
/// <param name="Subject">The subject, or <see langword="null"/> to send none.</param>
/// <param name="SessionId">The session, which a queue or topic with sessions needs, or <see langword="null"/>.</param>
/// <param name="Properties">The application properties, or <see langword="null"/> to send none.</param>
/// <param name="ScheduledTime">When the message becomes visible to receivers, or <see langword="null"/> for at once.</param>
public sealed record ServiceBusSendRequestV1(
	[ConnectionName("servicebus")] string Connection,
	string Destination,
	string Body,
	string MessageId,
	string? ContentType = null,
	string? Subject = null,
	string? SessionId = null,
	IReadOnlyDictionary<string, string>? Properties = null,
	DateTimeOffset? ScheduledTime = null) : BaseInput;
