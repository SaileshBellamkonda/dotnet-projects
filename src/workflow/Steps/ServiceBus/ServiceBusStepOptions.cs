// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.ServiceBus;

/// <summary>The options of the Service Bus steps, named by the service key of <c>AddServiceBusSteps</c>.</summary>
public sealed class ServiceBusStepOptions
{
	/// <summary>Gets the queues and topics that a step may send to.</summary>
	/// <value>Names of queues and topics; an entry ending in <c>*</c> matches by prefix. Empty by default, which refuses every destination.</value>
	public IList<string> AllowedDestinations { get; } = [];
}
