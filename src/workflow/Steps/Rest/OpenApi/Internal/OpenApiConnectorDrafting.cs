// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Store;

namespace GoldBull.Workflow.Steps.Rest.OpenApi.Internal;

internal sealed class OpenApiConnectorDrafting : IWorkflowConnectorImporter
{
	public WorkflowConnectorImport Import(Stream document, WorkflowConnectorImportOptions options)
	{
		ArgumentNullException.ThrowIfNull(document);
		ArgumentNullException.ThrowIfNull(options);

		OpenApiImportResult result = OpenApiConnectorImporter.Import(
			document, new OpenApiImportOptions { Name = options.Name, Version = options.Version, Operations = options.Operations });
		return new WorkflowConnectorImport
		{
			Document = result.Document,
			Errors = result.Errors,
			Warnings = result.Warnings,
			AuthenticationHints = result.AuthenticationHints,
		};
	}
}
