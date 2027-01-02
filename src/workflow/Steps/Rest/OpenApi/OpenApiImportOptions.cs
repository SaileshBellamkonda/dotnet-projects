// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Rest.OpenApi;

/// <summary>Says which connector to make from a document.</summary>
public sealed record OpenApiImportOptions
{
	/// <summary>Gets the name of the connector.</summary>
	/// <value>1 to 64 letters, digits, '-' and '_'.</value>
	public required string Name { get; init; }

	/// <summary>Gets the version of the connector.</summary>
	/// <value>A number from 1, which is the default.</value>
	public int Version { get; init; } = 1;

	/// <summary>Gets the operations to take.</summary>
	/// <value>Patterns, where <c>*</c> stands for any characters: one that starts with <c>/</c> matches paths, any other the <c>operationId</c>. Empty takes every operation, of at most 100.</value>
	public IReadOnlyList<string> Operations { get; init; } = [];
}
