// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.RabbitMq;

/// <summary>A message for <c>RabbitMq/Publish</c>.</summary>
/// <param name="Connection">The name of a connection of type <c>rabbitmq</c>.</param>
/// <param name="Exchange">The exchange; empty for the default exchange, which routes to the queue named by <paramref name="RoutingKey"/>.</param>
/// <param name="RoutingKey">The routing key.</param>
/// <param name="Body">The body, sent as UTF-8 text.</param>
/// <param name="MessageId">The id of the message, sent as <c>message_id</c>. A workflow passes <c>context.NewGuid()</c>, so a retry sends the same id.</param>
/// <param name="ContentType">The content type, or <see langword="null"/> to send none.</param>
/// <param name="Headers">The headers, or <see langword="null"/> to send none.</param>
public sealed record RabbitMqPublishRequestV1(
	[ConnectionName("rabbitmq")] string Connection,
	string Exchange,
	string RoutingKey,
	string Body,
	string MessageId,
	string? ContentType = null,
	IReadOnlyDictionary<string, string>? Headers = null) : BaseInput;
