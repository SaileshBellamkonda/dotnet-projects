// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>Drafts a connector document from an API description, without storing it.</summary>
/// <remarks>A host registers an implementation so that the workflow API can import. The description is untrusted input, and it is the only resource an implementation reads.</remarks>
public interface IWorkflowConnectorImporter
{
	/// <summary>Drafts a connector document.</summary>
	/// <param name="document">The description, such as an OpenAPI document.</param>
	/// <param name="options">The name and version of the connector and the operations to take.</param>
	/// <returns>The draft, or the errors that stopped the import.</returns>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	/// <exception cref="IOException">Thrown when the document cannot be read from its stream.</exception>
	WorkflowConnectorImport Import(Stream document, WorkflowConnectorImportOptions options);
}
