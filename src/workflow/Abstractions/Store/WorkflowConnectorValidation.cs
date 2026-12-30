// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>What a check of a connector document found.</summary>
public sealed record WorkflowConnectorValidation
{
	/// <summary>Gets why the document is refused.</summary>
	/// <value>The problems; empty for a document that can be published. A problem names a member of the document and never a value of it.</value>
	public IReadOnlyList<string> Problems { get; init; } = [];

	/// <summary>Gets the name of the connector.</summary>
	/// <value>The name, or <see langword="null"/> when there are problems.</value>
	public string? Name { get; init; }

	/// <summary>Gets the version of the connector.</summary>
	/// <value>The version, or 0 when there are problems.</value>
	public int Version { get; init; }

	/// <summary>Gets the names of the steps that the operations run as, without a service key.</summary>
	/// <value>One name per operation, such as <c>RestPublished/crm/get</c>; empty when there are problems.</value>
	public IReadOnlyList<string> StepNames { get; init; } = [];

	/// <summary>Gets how many steps the connector adds to the step catalogue.</summary>
	/// <value>A number of steps.</value>
	public int StepCount { get; init; }

	/// <summary>Gets how many bytes the step schemas of the connector take in the step catalogue.</summary>
	/// <value>A number of UTF-8 bytes.</value>
	public int SchemaBytes { get; init; }
}
