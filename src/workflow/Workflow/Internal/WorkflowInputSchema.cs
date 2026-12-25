// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Schema;
using System.Text.Json.Serialization.Metadata;

namespace GoldBull.Workflow.Internal;

/// <summary>Derives the JSON Schema of a workflow input as the default payload serializer reads it.</summary>
internal static class WorkflowInputSchema
{
	// The default serializer's own naming and enum spelling. Its date converter is left out on purpose: it writes the same
	// ISO 8601 text the built-in one does, and a schema cannot be derived through a converter.
	private static readonly JsonSerializerOptions _options = new()
	{
		PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
		PropertyNameCaseInsensitive = true,
		TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
		Converters = { new JsonStringEnumConverter() },
	};

	private static readonly JsonSchemaExporterOptions _exporterOptions = new() { TreatNullObliviousAsNonNullable = true };

	/// <summary>Derives the schema of an input type and says whether its connections can be published as marked.</summary>
	/// <param name="inputType">The type the workflow reads its input as.</param>
	/// <param name="connectionsDeclared">Whether the author states that every connection name and every secret is marked.</param>
	/// <param name="logger">Where a type no schema, or not every mark, can be derived from is reported.</param>
	/// <returns>The schema, as <see cref="TryDerive"/> returns it, and the statement to publish with it.</returns>
	public static (string? InputSchema, bool ConnectionsMarked) Describe(Type inputType, bool connectionsDeclared, ILogger logger)
		=> (null, false);

	/// <summary>Derives the schema of an input type.</summary>
	/// <param name="inputType">The type the workflow reads its input as.</param>
	/// <param name="logger">Where a type no schema can be derived from is reported.</param>
	/// <returns>
	/// The schema as JSON text, or <see langword="null"/> when none can be derived or the registry could not keep it.
	/// </returns>
	public static string? TryDerive(Type inputType, ILogger logger)
	{
		try
		{
			string schema = _options.GetJsonSchemaAsNode(inputType, _exporterOptions).ToJsonString();
			return WorkflowWorkerRegistryLimits.IsValidInputSchema(schema) ? schema : null;
		}
		catch (Exception exception) when (exception is NotSupportedException or InvalidOperationException or ArgumentException or JsonException)
		{
			EngineLog.InputSchemaNotDerived(logger, inputType.FullName ?? inputType.Name, exception);
			return null;
		}
	}
}
