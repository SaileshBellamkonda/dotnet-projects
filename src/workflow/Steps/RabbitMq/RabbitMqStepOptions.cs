// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.RabbitMq;

/// <summary>The options of the RabbitMq steps, named by the service key of <c>AddRabbitMqSteps</c>.</summary>
public sealed class RabbitMqStepOptions
{
	/// <summary>Gets the destinations that a step may publish to.</summary>
	/// <value>
	/// Entries of the form <c>{exchange}/{routingKey}</c>, the default exchange written as <c>/{queue}</c>; an entry ending in <c>*</c> matches by
	/// prefix. Empty by default, which refuses every destination.
	/// </value>
	public IList<string> AllowedDestinations { get; } = [];
}
