// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>Checks a connector document without storing it.</summary>
/// <remarks>A host registers an implementation so that the workflow API can publish connectors. The document is untrusted input.</remarks>
public interface IWorkflowConnectorValidator
{
	/// <summary>Checks a document.</summary>
	/// <param name="document">The document text.</param>
	/// <returns>The problems of the document, or what publishing it would add to a hub.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="document"/> is <see langword="null"/>.</exception>
	WorkflowConnectorValidation Validate(string document);
}
