// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Client;

/// <summary>A signal to send to a durable entity.</summary>
public sealed record SignalEntityRequest
{
	/// <summary>Gets the name of the operation to invoke.</summary>
	public required string Operation { get; init; }

	/// <summary>Gets the operation's input, forwarded byte-exact.</summary>
	public JsonElement? Input { get; init; }

	/// <summary>Gets the instant before which the signal must not be delivered, or <see langword="null"/> to deliver it as soon as possible.</summary>
	public DateTimeOffset? DeliverAt { get; init; }
}
