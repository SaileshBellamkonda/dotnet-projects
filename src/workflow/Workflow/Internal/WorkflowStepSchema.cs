// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

using GoldBull.Workflow.Attributes;

namespace GoldBull.Workflow.Internal;

/// <summary>Derives the catalogue entry of a step that runs a method, as <see cref="MethodStep"/> reads and writes it.</summary>
internal static class WorkflowStepSchema
{
	/// <summary>Describes a step method.</summary>
	/// <param name="method">The method the step runs, with its <see cref="StepAttribute"/>.</param>
	/// <param name="name">The name the step is registered under, a service key prefix included.</param>
	/// <param name="version">The version the step is registered under.</param>
	/// <param name="serializer">The payload serializer of the worker.</param>
	/// <param name="logger">Where a method no schema can be derived from is reported.</param>
	/// <returns>The entry of the step.</returns>
	/// <remarks>
	/// <para>
	/// The input schema is an object with one property for each parameter the step reads from its input, in declaration
	/// order, which is also the order of the values in the input array.
	/// </para>
	/// <para>
	/// A generic method has no schema, and neither has any step of a worker with a serializer of its own. A schema is
	/// given however large it is: the registry limits are applied to the registration as a whole.
	/// </para>
	/// </remarks>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A method that cannot be described must not stop the worker from starting.")]
	public static WorkflowStepDescriptor Describe(MethodInfo method, string name, string version, IPayloadSerializer serializer, ILogger logger)
	{
		ArgumentNullException.ThrowIfNull(method);
		ArgumentNullException.ThrowIfNull(serializer);

		StepAttribute? attribute = method.GetCustomAttribute<StepAttribute>();
		WorkflowStepDescriptor step = new()
		{
			Name = name,
			Version = version,
			Label = attribute?.Label,
			Description = attribute?.Description,
		};

		// Only the default serializer's reading of a type is known, and a generic input starts with its type names.
		if (serializer is not JsonPayloadSerializer || method.ContainsGenericParameters)
		{
			return step;
		}

		Exception? failure = null;
		ParameterInfo[] parameters = [.. method.GetParameters()
			.Where(static parameter => parameter.ParameterType != typeof(StepRunContext) && parameter.ParameterType != typeof(CancellationToken))];
		try
		{
			step = step with { InputSchema = Input(parameters) };
			if (attribute?.ConnectionsMarked == true)
			{
				if (parameters.All(static parameter => WorkflowInputSchema.ShowsEveryMark(parameter.ParameterType)))
				{
					step = step with { ConnectionsMarked = true };
				}
				else
				{
					CatalogLog.ConnectionMarksHidden(logger, name);
				}
			}
		}
		catch (Exception exception) when (!exception.IsFatal())
		{
			failure = exception;
		}

		try
		{
			step = step with { OutputSchema = Output(method) };
		}
		catch (Exception exception) when (!exception.IsFatal())
		{
			failure ??= exception;
		}

		if (failure is not null)
		{
			CatalogLog.StepSchemaNotDerived(logger, name, version, failure);
		}

		return step;
	}

	/// <summary>Builds the object schema of the values of the input array, one property for each.</summary>
	private static string Input(ParameterInfo[] parameters)
	{
		NullabilityInfoContext nullability = new();
		JsonObject properties = [];
		JsonArray required = [];
		foreach (ParameterInfo parameter in parameters)
		{
			string property = parameter.Name!;
			JsonNode schema = WorkflowInputSchema.Export(parameter.ParameterType);
			MoveReferences(schema, "#/properties/" + property);
			AllowNull(schema, nullability.Create(parameter));
			properties[property] = SchemaMarks.Mark(schema, parameter);
			if (!parameter.IsOptional)
			{
				required.Add(property);
			}
		}

		JsonObject input = new() { ["type"] = "object", ["properties"] = properties };
		if (required.Count > 0)
		{
			input["required"] = required;
		}

		return input.ToJsonString();
	}

	/// <summary>Builds the schema of what the step serializes, or <see langword="null"/> for a step without a result.</summary>
	private static string? Output(MethodInfo method)
	{
		// As MethodStep does: anything with an awaiter is awaited, and its result is what is serialized.
		MethodInfo? getResult = method.ReturnType.GetMethod(nameof(Task.GetAwaiter))?.ReturnType.GetMethod(nameof(TaskAwaiter.GetResult));
		Type result = getResult?.ReturnType ?? method.ReturnType;
		if (result == typeof(void))
		{
			return null;
		}

		JsonNode schema = WorkflowInputSchema.Export(result);
		NullabilityInfo returned = new NullabilityInfoContext().Create(method.ReturnParameter);
		if (getResult is null)
		{
			AllowNull(schema, returned);
		}
		else if (returned.GenericTypeArguments is [NullabilityInfo awaited])
		{
			AllowNull(schema, awaited);
		}

		return schema.ToJsonString();
	}

	// The exporter reads nullable annotations of members, and a type on its own has none.
	private static void AllowNull(JsonNode schema, NullabilityInfo nullability)
	{
		if (nullability.ReadState == NullabilityState.Nullable && schema is JsonObject typed && typed["type"] is JsonValue type)
		{
			typed["type"] = new JsonArray(type.DeepClone(), "null");
		}
	}

	// A reference is written from the root of the type it was exported for, which is now a property of the input.
	private static void MoveReferences(JsonNode? schema, string root)
	{
		if (schema is JsonArray items)
		{
			foreach (JsonNode? item in items)
			{
				MoveReferences(item, root);
			}
		}
		else if (schema is JsonObject members)
		{
			if (members["$ref"] is JsonValue reference && reference.TryGetValue(out string? target) && target.StartsWith('#'))
			{
				members["$ref"] = root + target[1..];
			}

			foreach (JsonNode? member in members.Select(static member => member.Value))
			{
				MoveReferences(member, root);
			}
		}
	}
}
