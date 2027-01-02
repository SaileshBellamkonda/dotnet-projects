// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.RabbitMq;

/// <summary>A message that the broker confirmed.</summary>
/// <param name="Exchange">The exchange; empty for the default exchange.</param>
/// <param name="RoutingKey">The routing key.</param>
/// <param name="MessageId">The id the message was sent with.</param>
public sealed record RabbitMqPublishResultV1(
	string Exchange,
	string RoutingKey,
	string MessageId) : BaseResult;
