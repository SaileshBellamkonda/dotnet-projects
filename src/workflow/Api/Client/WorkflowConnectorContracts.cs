// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

namespace GoldBull.Workflow.Api.Client;

/// <summary>One version of a published connector, without its document.</summary>
public sealed record WorkflowConnectorResponse
{
	/// <summary>Gets the name of the connector.</summary>
	/// <value>The name.</value>
	public required string Name { get; init; }

	/// <summary>Gets the version.</summary>
	/// <value>A number from 1.</value>
	public required int Version { get; init; }

	/// <summary>Gets the status.</summary>
	/// <value><c>Active</c>, <c>Retired</c> or <c>Blocked</c>.</value>
	public required string Status { get; init; }

	/// <summary>Gets the SHA-256 of the document.</summary>
	/// <value>Lower-case hexadecimal.</value>
	public required string Sha256 { get; init; }

	/// <summary>Gets when the version was published.</summary>
	/// <value>A time in UTC.</value>
	public required DateTime CreatedAt { get; init; }

	/// <summary>Gets who published it.</summary>
	/// <value>The caller, or <see langword="null"/>.</value>
	public string? CreatedBy { get; init; }

	/// <summary>Gets when the status last changed.</summary>
	/// <value>A time in UTC.</value>
	public required DateTime UpdatedAt { get; init; }

	/// <summary>Gets who changed the status last.</summary>
	/// <value>The caller, or <see langword="null"/>.</value>
	public string? UpdatedBy { get; init; }
}

/// <summary>One version of a published connector with its document.</summary>
public sealed record WorkflowConnectorDetailResponse
{
	/// <summary>Gets the version without its document.</summary>
	/// <value>The version.</value>
	public required WorkflowConnectorResponse Connector { get; init; }

	/// <summary>Gets the document.</summary>
	/// <value>The document text.</value>
	public required string Document { get; init; }

	/// <summary>Gets the names of the steps that the operations run as.</summary>
	/// <value>The names; empty when the server cannot read the document.</value>
	public IReadOnlyList<string> StepNames { get; init; } = [];

	/// <summary>Gets whether <see cref="StepNames"/> carry the service key of the hub's workers.</summary>
	/// <value><see langword="false"/> when no live worker shows the key.</value>
	public bool StepNamesKeyed { get; init; }
}

/// <summary>What a check of a connector document found.</summary>
public sealed record WorkflowConnectorValidationResponse
{
	/// <summary>Gets why the document is refused.</summary>
	/// <value>The problems; empty for a document that can be published.</value>
	public IReadOnlyList<string> Problems { get; init; } = [];

	/// <summary>Gets the name of the connector.</summary>
	/// <value>The name, or <see langword="null"/> when there are problems.</value>
	public string? Name { get; init; }

	/// <summary>Gets the version of the connector.</summary>
	/// <value>The version, or 0 when there are problems.</value>
	public int Version { get; init; }

	/// <summary>Gets the names of the steps that the operations run as.</summary>
	/// <value>One name per operation.</value>
	public IReadOnlyList<string> StepNames { get; init; } = [];

	/// <summary>Gets whether <see cref="StepNames"/> carry the service key of the hub's workers.</summary>
	/// <value><see langword="false"/> when no live worker shows the key.</value>
	public bool StepNamesKeyed { get; init; }

	/// <summary>Gets how many steps the connector adds to the step catalogue.</summary>
	/// <value>A number of steps.</value>
	public int StepCount { get; init; }

	/// <summary>Gets how many bytes its step schemas take in the step catalogue.</summary>
	/// <value>A number of bytes.</value>
	public int SchemaBytes { get; init; }
}

/// <summary>The draft of an import.</summary>
public sealed record WorkflowConnectorImportResponse
{
	/// <summary>Gets the drafted connector document.</summary>
	/// <value>The text, or <see langword="null"/> when there are errors.</value>
	public string? Document { get; init; }

	/// <summary>Gets why there is no draft.</summary>
	/// <value>The errors; empty after a successful import.</value>
	public IReadOnlyList<string> Errors { get; init; } = [];

	/// <summary>Gets what was left out or changed.</summary>
	/// <value>The warnings.</value>
	public IReadOnlyList<string> Warnings { get; init; } = [];

	/// <summary>Gets how the connection has to authenticate.</summary>
	/// <value>Settings of the connection to set, without values.</value>
	public IReadOnlyList<string> AuthenticationHints { get; init; } = [];
}

/// <summary>A test run of one operation.</summary>
public sealed record TestWorkflowConnectorRequest
{
	/// <summary>Gets the name of the connection to call through.</summary>
	/// <value>A connection that grants the step.</value>
	public required string Connection { get; init; }

	/// <summary>Gets the arguments of the operation.</summary>
	/// <value>A JSON object, or <see langword="null"/> for none.</value>
	public JsonElement? Arguments { get; init; }
}
