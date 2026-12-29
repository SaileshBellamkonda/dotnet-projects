// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>A connector version to publish, and the room the hub has for it.</summary>
/// <remarks>
/// The store does not read <see cref="Document"/>: the caller has validated it and says how many steps and schema bytes
/// it brings.
/// </remarks>
public sealed record WorkflowConnectorPublication
{
	/// <summary>Gets the name of the connector.</summary>
	public required string Name { get; init; }

	/// <summary>Gets the version, from 1.</summary>
	public required int Version { get; init; }

	/// <summary>Gets the document, which the store keeps byte for byte.</summary>
	public required string Document { get; init; }

	/// <summary>Gets the number of steps the version adds to a worker's catalogue.</summary>
	public required int StepCount { get; init; }

	/// <summary>Gets the UTF-8 bytes of the schemas of those steps.</summary>
	public required int SchemaBytes { get; init; }

	/// <summary>Gets the most steps the active versions of the hub may have together, this one included.</summary>
	public required int MaxActiveSteps { get; init; }

	/// <summary>Gets the most schema bytes the active versions of the hub may have together, this one included.</summary>
	public required int MaxActiveSchemaBytes { get; init; }
}
