// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

using GoldBull.Workflow.Store;

namespace GoldBull.Workflow.Api.Contracts;

/// <summary>One version of a published connector, without its document.</summary>
internal sealed record ConnectorResponse
{
	/// <summary>Gets the name of the connector.</summary>
	public required string Name { get; init; }

	/// <summary>Gets the version.</summary>
	public required int Version { get; init; }

	/// <summary>Gets whether the version is active, retired or blocked.</summary>
	public required WorkflowConnectorStatus Status { get; init; }

	/// <summary>Gets the SHA-256 of the document, in lower-case hexadecimal.</summary>
	public required string Sha256 { get; init; }

	/// <summary>Gets when the version was published, in UTC.</summary>
	public required DateTime CreatedAt { get; init; }

	/// <summary>Gets who published it.</summary>
	public string? CreatedBy { get; init; }

	/// <summary>Gets when the status last changed, in UTC.</summary>
	public required DateTime UpdatedAt { get; init; }

	/// <summary>Gets who changed the status last.</summary>
	public string? UpdatedBy { get; init; }

	/// <summary>Describes a stored version.</summary>
	public static ConnectorResponse From(WorkflowConnectorVersion row) => new()
	{
		Name = row.Name,
		Version = row.Version,
		Status = row.Status,
		Sha256 = row.Sha256,
		CreatedAt = row.CreatedAt,
		CreatedBy = row.CreatedBy,
		UpdatedAt = row.UpdatedAt,
		UpdatedBy = row.UpdatedBy,
	};
}

/// <summary>One version of a published connector with its document.</summary>
internal sealed record ConnectorDetailResponse
{
	/// <summary>Gets the version without its document.</summary>
	public required ConnectorResponse Connector { get; init; }

	/// <summary>Gets the document.</summary>
	public required string Document { get; init; }

	/// <summary>Gets the names of the steps that the operations run as; empty when the document is not readable.</summary>
	public required IReadOnlyList<string> StepNames { get; init; }

	/// <summary>Gets whether <see cref="StepNames"/> carry the service key of the hub's workers. False when no live worker shows it.</summary>
	public required bool StepNamesKeyed { get; init; }
}

/// <summary>What a check of a connector document found.</summary>
internal sealed record ConnectorValidationResponse
{
	/// <summary>Gets why the document is refused; empty for a document that can be published.</summary>
	public required IReadOnlyList<string> Problems { get; init; }

	/// <summary>Gets the name of the connector, or <see langword="null"/> when there are problems.</summary>
	public string? Name { get; init; }

	/// <summary>Gets the version of the connector, or 0 when there are problems.</summary>
	public int Version { get; init; }

	/// <summary>Gets the names of the steps that the operations run as.</summary>
	public IReadOnlyList<string> StepNames { get; init; } = [];

	/// <summary>Gets whether <see cref="StepNames"/> carry the service key of the hub's workers. False when no live worker shows it.</summary>
	public bool StepNamesKeyed { get; init; }

	/// <summary>Gets how many steps the connector adds to the step catalogue.</summary>
	public int StepCount { get; init; }

	/// <summary>Gets how many bytes its step schemas take in the step catalogue.</summary>
	public int SchemaBytes { get; init; }
}

/// <summary>The draft of an import.</summary>
internal sealed record ConnectorImportResponse
{
	/// <summary>Gets the drafted document, or <see langword="null"/> when there are errors.</summary>
	public string? Document { get; init; }

	/// <summary>Gets why there is no draft.</summary>
	public required IReadOnlyList<string> Errors { get; init; }

	/// <summary>Gets what was left out or changed.</summary>
	public required IReadOnlyList<string> Warnings { get; init; }

	/// <summary>Gets how the connection has to authenticate.</summary>
	public required IReadOnlyList<string> AuthenticationHints { get; init; }
}

/// <summary>A test run of one operation.</summary>
internal sealed record ConnectorTestRequest
{
	/// <summary>Gets the name of the connection to call through.</summary>
	public string? Connection { get; init; }

	/// <summary>Gets the arguments of the operation, a JSON object.</summary>
	public JsonElement? Arguments { get; init; }
}
