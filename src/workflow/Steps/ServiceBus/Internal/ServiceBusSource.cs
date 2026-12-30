// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.ServiceBus.Internal;

/// <summary>What a consumer reads: a queue, or a subscription of a topic.</summary>
/// <param name="Queue">The queue, or empty.</param>
/// <param name="Topic">The topic, or empty.</param>
/// <param name="Subscription">The subscription of the topic, or empty.</param>
internal sealed record ServiceBusSource(string Queue, string Topic, string Subscription)
{
	/// <inheritdoc/>
	public override string ToString() => Queue.Length > 0 ? Queue : $"{Topic}/{Subscription}";
}
