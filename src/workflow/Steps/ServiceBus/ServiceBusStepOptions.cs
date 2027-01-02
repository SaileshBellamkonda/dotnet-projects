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

	/// <summary>Gets or sets whether a connection string may use AMQP without TLS.</summary>
	/// <value>
	/// <see langword="false"/> by default: a connection string with <c>UseDevelopmentEmulator=true</c>, which the Service Bus emulator needs, is
	/// then refused. Without TLS the key and every message cross the network as they are. The unkeyed options also decide this for the consumers
	/// and the connection tester.
	/// </value>
	public bool AllowPlaintext { get; set; }
}
