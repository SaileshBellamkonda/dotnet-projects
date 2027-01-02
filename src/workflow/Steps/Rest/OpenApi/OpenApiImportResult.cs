// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Rest.OpenApi;

/// <summary>What an import produced.</summary>
public sealed record OpenApiImportResult
{
	/// <summary>Gets the definition.</summary>
	/// <value>The definition, or <see langword="null"/> when there are errors.</value>
	public RestConnectorDefinition? Definition { get; init; }

	/// <summary>Gets the definition as its JSON document.</summary>
	/// <value>The text that <see cref="RestConnectorDefinition.Load"/> reads, or <see langword="null"/> when there are errors.</value>
	public string? Document { get; init; }

	/// <summary>Gets why there is no definition.</summary>
	/// <value>The errors; empty after a successful import.</value>
	public IReadOnlyList<string> Errors { get; init; } = [];

	/// <summary>Gets what was left out or changed.</summary>
	/// <value>The warnings. They name parts of the document and quote no value of it.</value>
	public IReadOnlyList<string> Warnings { get; init; } = [];

	/// <summary>Gets how the connection has to authenticate, as the security schemes of the document say.</summary>
	/// <value>Settings of the connection to set, without values.</value>
	public IReadOnlyList<string> AuthenticationHints { get; init; } = [];
}
