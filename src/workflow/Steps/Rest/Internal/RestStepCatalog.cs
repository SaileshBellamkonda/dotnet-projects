// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

using GoldBull.Workflow.Store;

namespace GoldBull.Workflow.Steps.Rest.Internal;

/// <summary>Describes the steps of a connector for the step catalogue, and refuses what the catalogue of a worker cannot hold.</summary>
internal static class RestStepCatalog
{
	private const int MAX_NAMED_OPERATIONS = 10;

	private static readonly JsonSerializerOptions _options = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

	public static string StepName(string? serviceKey, string connector, string operation)
		=> serviceKey is null ? $"Rest/{connector}/{operation}" : $"{serviceKey}/Rest/{connector}/{operation}";

	public static long SchemaBytes(WorkflowStepDescriptor step)
		=> Encoding.UTF8.GetByteCount(step.InputSchema ?? string.Empty) + Encoding.UTF8.GetByteCount(step.OutputSchema ?? string.Empty);

	/// <summary>Describes each operation as a step.</summary>
	/// <param name="definition">The connector.</param>
	/// <param name="serviceKey">The key of the worker, if any.</param>
	/// <param name="registered">The connectors the worker has, whose steps count against the same limits.</param>
	/// <exception cref="RestConnectorDefinitionException">A step does not fit into the catalogue. A worker would otherwise drop it from the list without a word.</exception>
	public static List<WorkflowStepDescriptor> Describe(RestConnectorDefinition definition, string? serviceKey, IReadOnlyList<RestConnectorRegistration> registered)
	{
		List<WorkflowStepDescriptor> steps = [];
		List<string> unfit = [];
		foreach ((string name, RestOperationDefinition operation) in definition.Operations)
		{
			WorkflowStepDescriptor step = Descriptor(definition, StepName(serviceKey, definition.Name, name), operation);
			if (!Fits(step))
			{
				unfit.Add(name);
			}

			steps.Add(step);
		}

		if (unfit.Count > 0)
		{
			throw Refused(definition, unfit, "a step name or schema is larger or more deeply nested than the step catalogue holds.");
		}

		if (registered.Sum(other => other.Steps) + steps.Count > WorkflowWorkerRegistryLimits.MAX_STEPS)
		{
			throw Refused(definition, definition.Operations.Keys, $"a worker publishes at most {WorkflowWorkerRegistryLimits.MAX_STEPS} steps.");
		}

		return registered.Sum(other => other.SchemaBytes) + steps.Sum(SchemaBytes) <= WorkflowWorkerRegistryLimits.MAX_TOTAL_STEP_SCHEMA_BYTES
			? steps
			: throw Refused(definition, definition.Operations.Keys, $"the step schemas of a worker take at most {WorkflowWorkerRegistryLimits.MAX_TOTAL_STEP_SCHEMA_BYTES} bytes.");
	}

	/// <summary>Describes one operation of a connector as the step of a given name.</summary>
	public static WorkflowStepDescriptor Descriptor(RestConnectorDefinition definition, string stepName, RestOperationDefinition operation) => new()
	{
		Name = stepName,
		Version = string.Create(CultureInfo.InvariantCulture, $"V{definition.Version}"),
		Label = operation.Label,
		Description = operation.Description,
		InputSchema = InputSchema(definition.ConnectionType, operation),
		OutputSchema = OutputSchema(operation),
		ConnectionsMarked = true,
	};

	/// <summary>Whether the step catalogue can hold the step; the service key counts in its name.</summary>
	public static bool Fits(WorkflowStepDescriptor step)
		=> step.Name.Length <= WorkflowWorkerRegistryLimits.MAX_NAME_LENGTH
			&& WorkflowWorkerRegistryLimits.IsValidInputSchema(step.InputSchema)
			&& WorkflowWorkerRegistryLimits.IsValidInputSchema(step.OutputSchema);

	private static RestConnectorDefinitionException Refused(RestConnectorDefinition definition, IEnumerable<string> operations, string problem)
	{
		List<string> named = [.. operations];
		string list = string.Join(", ", named.Take(MAX_NAMED_OPERATIONS));
		string more = named.Count > MAX_NAMED_OPERATIONS ? string.Create(CultureInfo.InvariantCulture, $" and {named.Count - MAX_NAMED_OPERATIONS} more") : string.Empty;
		return new RestConnectorDefinitionException(null, null, $"connector '{definition.Name}', operations {list}{more}: {problem}");
	}

	// The step input is the array [connection, arguments, idempotencyKey]; the catalogue names its places.
	private static string InputSchema(string connectionType, RestOperationDefinition operation)
	{
		JsonObject properties = new()
		{
			["connection"] = new JsonObject { ["type"] = "string", ["x-connection"] = connectionType },
			["arguments"] = operation.Input is { } input ? JsonNode.Parse(input.GetRawText()) : new JsonObject { ["type"] = "object" },
		};
		if (operation.IdempotencyHeader is not null)
		{
			properties["idempotencyKey"] = new JsonObject { ["type"] = "string" };
		}

		JsonArray required = ["connection"];
		if (operation.Input is { } schema && schema.TryGetProperty("required", out JsonElement names) && names.GetArrayLength() > 0)
		{
			required.Add((JsonNode)"arguments");
		}

		return new JsonObject { ["type"] = "object", ["properties"] = properties, ["required"] = required }.ToJsonString(_options);
	}

	private static string OutputSchema(RestOperationDefinition operation)
	{
		JsonObject properties = new()
		{
			["status"] = new JsonObject { ["type"] = "integer" },
			["body"] = operation.Output?.Schema is { } body ? JsonNode.Parse(body.GetRawText()) : new JsonObject(),
			["pages"] = new JsonObject { ["type"] = "integer" },
			["truncated"] = new JsonObject { ["type"] = "boolean" },
		};
		return new JsonObject { ["type"] = "object", ["properties"] = properties }.ToJsonString(_options);
	}
}
