// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.ServiceBus;

/// <summary>A message that the service accepted.</summary>
/// <param name="Destination">The queue or topic.</param>
/// <param name="MessageId">The id the message was sent with.</param>
public sealed record ServiceBusSendResultV1(
	string Destination,
	string MessageId) : BaseResult;
