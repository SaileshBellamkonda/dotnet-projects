// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Rest.Model;

/// <summary>What a response status means for a step.</summary>
public sealed record RestErrorMapping
{
	/// <summary>Gets what the step does.</summary>
	/// <value>The outcome.</value>
	public required RestErrorOutcome Outcome { get; init; }

	/// <summary>Gets the JMESPath expression over the response body that selects the text of the failure.</summary>
	/// <value>An expression, or <see langword="null"/> for a failure without a message from the service.</value>
	public string? Message { get; init; }
}
