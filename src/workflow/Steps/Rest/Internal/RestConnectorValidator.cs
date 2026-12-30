// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Text;

using GoldBull.Workflow.Store;

namespace GoldBull.Workflow.Steps.Rest.Internal;

internal sealed class RestConnectorValidator : IWorkflowConnectorValidator
{
	private const int MAX_PROBLEMS = 10;

	// Throws on a lone surrogate, which the default encoding would replace and so change the document.
	private static readonly UTF8Encoding _strictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The loader reads a hostile document; whatever it fails with, the document is refused.")]
	public WorkflowConnectorValidation Validate(string document)
	{
		ArgumentNullException.ThrowIfNull(document);
		if (document.Length > RestConnectorReader.MAX_DOCUMENT_BYTES)
		{
			return Refused("The connector definition is refused: it is larger than 1 MiB.");
		}

		// A database keeps no zero character in a text.
		if (document.Contains('\0', StringComparison.Ordinal))
		{
			return Refused("The connector definition is refused: it holds a zero character.");
		}

		try
		{
			return Describe(RestConnectorReader.Parse(_strictUtf8.GetBytes(document)));
		}
		catch (RestConnectorDefinitionException refused)
		{
			return Refused(refused.Message);
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			// The message of anything else could quote the document.
			return Refused($"The connector definition is refused: it could not be read ({exception.GetType().Name}).");
		}
	}

	private static WorkflowConnectorValidation Refused(string problem) => new() { Problems = [problem] };

	// The same descriptors the worker publishes, so the store counts what the step catalogue will hold.
	private static WorkflowConnectorValidation Describe(RestConnectorDefinition definition)
	{
		List<string> problems = [];

		// The API serves POST connectors/validate and connectors/import, so a connector of one of these names could not be
		// published under its own route. Routes ignore case.
		if (string.Equals(definition.Name, "validate", StringComparison.OrdinalIgnoreCase) || string.Equals(definition.Name, "import", StringComparison.OrdinalIgnoreCase))
		{
			problems.Add("The member 'name' of the connector definition is refused: 'validate' and 'import' cannot be published.");
		}

		List<string> names = [];
		long bytes = 0;
		foreach ((string operation, RestOperationDefinition described) in definition.Operations)
		{
			string name = $"{WorkflowPublishedSteps.PREFIX}{definition.Name}/{operation}";
			WorkflowStepDescriptor step = RestStepCatalog.Descriptor(definition, name, described);
			if (!RestStepCatalog.Fits(step) && problems.Count < MAX_PROBLEMS)
			{
				problems.Add($"The operation '{operation}' of the connector definition is refused: its step schema is larger or more deeply nested than the step catalogue holds.");
			}

			names.Add(name);
			bytes += RestStepCatalog.SchemaBytes(step);
		}

		if (names.Count > WorkflowWorkerRegistryLimits.MAX_STEPS)
		{
			problems.Add($"The connector definition is refused: a worker publishes at most {WorkflowWorkerRegistryLimits.MAX_STEPS} steps.");
		}

		if (bytes > WorkflowWorkerRegistryLimits.MAX_TOTAL_STEP_SCHEMA_BYTES)
		{
			problems.Add($"The connector definition is refused: the step schemas of a worker take at most {WorkflowWorkerRegistryLimits.MAX_TOTAL_STEP_SCHEMA_BYTES} bytes.");
		}

		return problems.Count > 0
			? new WorkflowConnectorValidation { Problems = problems }
			: new WorkflowConnectorValidation
			{
				Name = definition.Name,
				Version = definition.Version,
				StepNames = names,
				StepCount = names.Count,
				SchemaBytes = (int)bytes,
			};
	}
}
