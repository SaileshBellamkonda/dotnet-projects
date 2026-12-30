// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Kafka;

/// <summary>The options of the Kafka steps, named by the service key of <c>AddKafkaSteps</c>.</summary>
public sealed class KafkaStepOptions
{
	/// <summary>Gets the topics that a step may produce to.</summary>
	/// <value>Topic names; an entry ending in <c>*</c> matches by prefix. Empty by default, which refuses every topic.</value>
	public IList<string> AllowedDestinations { get; } = [];

	/// <summary>Gets or sets whether a connection may use a protocol without TLS.</summary>
	/// <value>
	/// <see langword="false"/> by default: a connection with the security protocol <c>Plaintext</c> or <c>SaslPlaintext</c> is then refused.
	/// Without TLS the password and every record cross the network as they are. The unkeyed options also decide this for the consumers and the
	/// connection tester.
	/// </value>
	public bool AllowPlaintext { get; set; }
}
