// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;
using System.Text.Json.Schema;
using System.Text.Json.Serialization.Metadata;

namespace GoldBull.Workflow.Internal;

/// <summary>Derives the JSON Schema of a value as the default payload serializer reads and writes it.</summary>
internal static class WorkflowInputSchema
{
	// The default serializer's own naming and enum spelling. Its date converter is left out on purpose: it writes the same
	// ISO 8601 text the built-in one does, and a schema cannot be derived through a converter.
	private static readonly JsonSerializerOptions _options = new()
	{
		PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
		PropertyNameCaseInsensitive = true,
		TypeInfoResolver = new DefaultJsonTypeInfoResolver { Modifiers = { AvoidDefaultsThatCannotBeWritten } },
		Converters = { new JsonStringEnumConverter() },
	};

	private static readonly JsonSchemaExporterOptions _exporterOptions = new()
	{
		TreatNullObliviousAsNonNullable = true,
		TransformSchemaNode = SchemaMarks.Transform,
	};

	// The exporter of the runtime fails on a value type constructor parameter declared "= default", such as a TimeSpan,
	// whose default reflection reports as null. Such a type is read as one without a constructor, which keeps the
	// exporter away from the defaults, and what the constructor requires is put back.
	private static void AvoidDefaultsThatCannotBeWritten(JsonTypeInfo info)
	{
		if (info.Kind != JsonTypeInfoKind.Object
			|| info.Type.GetConstructors().FirstOrDefault(static constructor => constructor.GetParameters().Any(IsUnwritableDefault)) is not { } constructor)
		{
			return;
		}

		// Never called: these options only describe types.
		info.CreateObject = static () => throw new NotSupportedException();
		ParameterInfo[] parameters = constructor.GetParameters();
		foreach (JsonPropertyInfo property in info.Properties)
		{
			if (property.AttributeProvider is not MemberInfo member
				|| parameters.FirstOrDefault(parameter => string.Equals(parameter.Name, member.Name, StringComparison.OrdinalIgnoreCase)) is not { } filledBy)
			{
				continue;
			}

			// A property a base record declares does not carry what the derived constructor says about it.
			if (!SchemaMarks.IsMarked(member))
			{
				property.AttributeProvider = filledBy;
			}

			if (!filledBy.HasDefaultValue)
			{
				// A required property needs a way to be set.
				property.Set ??= static (_, _) => { };
				property.IsRequired = true;
			}
		}
	}

	private static bool IsUnwritableDefault(ParameterInfo parameter)
		=> parameter is { HasDefaultValue: true, DefaultValue: null, ParameterType.IsValueType: true }
			&& Nullable.GetUnderlyingType(parameter.ParameterType) is null;

	/// <summary>Writes the schema of a type, with its marks.</summary>
	/// <param name="type">The type.</param>
	/// <returns>The schema. Its references are relative to itself.</returns>
	/// <remarks>Throws whatever the serializer throws for a type it cannot read.</remarks>
	public static JsonNode Export(Type type) => _options.GetJsonSchemaAsNode(type, _exporterOptions);

	/// <summary>Tells whether the schema of a type shows every mark below it.</summary>
	/// <param name="type">The type.</param>
	/// <returns><see langword="false"/> when a converter hides a marked member.</returns>
	/// <remarks>Throws whatever the serializer throws for a type it cannot read.</remarks>
	public static bool ShowsEveryMark(Type type) => SchemaMarks.AllShow(type, _options);

	/// <summary>Derives the schema of an input type and says whether its connections can be published as marked.</summary>
	/// <param name="inputType">The type the workflow reads its input as.</param>
	/// <param name="connectionsDeclared">Whether the author states that every connection name and every secret is marked.</param>
	/// <param name="logger">Where a type no schema, or not every mark, can be derived from is reported.</param>
	/// <returns>The schema, as <see cref="TryDerive"/> returns it, and the statement to publish with it.</returns>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A type that cannot be described must not stop the worker from starting.")]
	public static (string? InputSchema, bool ConnectionsMarked) Describe(Type inputType, bool connectionsDeclared, ILogger logger)
	{
		string? schema = TryDerive(inputType, logger);
		if (schema is null || !connectionsDeclared)
		{
			return (schema, false);
		}

		string name = inputType.FullName ?? inputType.Name;
		try
		{
			if (ShowsEveryMark(inputType))
			{
				return (schema, true);
			}

			CatalogLog.ConnectionMarksHidden(logger, name);
		}
		catch (Exception exception) when (!exception.IsFatal())
		{
			EngineLog.InputSchemaNotDerived(logger, name, exception);
		}

		return (schema, false);
	}

	/// <summary>Derives the schema of an input type.</summary>
	/// <param name="inputType">The type the workflow reads its input as.</param>
	/// <param name="logger">Where a type no schema can be derived from is reported.</param>
	/// <returns>
	/// The schema as JSON text, or <see langword="null"/> when none can be derived or the registry could not keep it.
	/// </returns>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A type that cannot be described must not stop the worker from starting.")]
	public static string? TryDerive(Type inputType, ILogger logger)
	{
		try
		{
			string schema = Export(inputType).ToJsonString();
			return WorkflowWorkerRegistryLimits.IsValidInputSchema(schema) ? schema : null;
		}
		catch (Exception exception) when (!exception.IsFatal())
		{
			EngineLog.InputSchemaNotDerived(logger, inputType.FullName ?? inputType.Name, exception);
			return null;
		}
	}
}
