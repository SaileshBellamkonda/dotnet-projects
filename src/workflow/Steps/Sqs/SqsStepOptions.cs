// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Sqs;

/// <summary>The options of the SQS steps, named by the service key of <c>AddSqsSteps</c>.</summary>
public sealed class SqsStepOptions
{
	/// <summary>Gets the queues that a step may send to.</summary>
	/// <value>Queue names; an entry ending in <c>*</c> matches by prefix. Empty by default, which refuses every queue.</value>
	public IList<string> AllowedDestinations { get; } = [];

	/// <summary>Gets or sets whether a connection may name a service that is reached without TLS.</summary>
	/// <value>
	/// <see langword="false"/> by default: a connection whose <c>ServiceUrl</c> starts with <c>http:</c> is then refused. Without TLS every message
	/// crosses the network as it is. The unkeyed options also decide this for the consumers and the connection tester.
	/// </value>
	public bool AllowPlaintext { get; set; }
}
