// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Data.Internal;

internal sealed partial class DatabaseSteps
{
	/// <summary>
	/// Converts parameter values to appropriate database types, handling special cases like JSON arrays.
	/// </summary>
	/// <param name="paramValue">The parameter value to convert.</param>
	/// <returns>
	/// The converted parameter value, or <see langword="null"/> if the input is <see langword="null"/>.
	/// </returns>
	/// <remarks>
	/// <para>
	/// Two JSON shapes reach this method. A caller that hands the step a <see cref="Dictionary{TKey, TValue}"/>
	/// in-process keeps whatever it put in it, so a JSON array arrives as a <see cref="JsonArray"/>. A caller that
	/// schedules the step through the worker does not: the argument list is serialized and rehydrated, and
	/// <see cref="Dictionary{TKey, TValue}"/> of <see cref="object"/> rehydrates every value as a
	/// <see cref="JsonElement"/> regardless of what it was. Both shapes are handled, so the same step behaves
	/// identically whether it is called directly or dispatched.
	/// </para>
	/// <para>
	/// Empty JSON arrays are converted to empty string arrays, since an empty array carries no element to infer a
	/// type from. The element type is chosen from the first element's <see cref="JsonValueKind"/> rather than by
	/// calling <see cref="JsonSerializer.Deserialize(JsonNode, Type, JsonSerializerOptions)"/> with a constructed
	/// <see cref="List{T}"/> type: that overload is annotated as requiring unreferenced and dynamic code, which
	/// this assembly cannot use because it is built AOT-compatible.
	/// </para>
	/// </remarks>
	private static object? ConvertParameterType(object? paramValue)
	{
		if (paramValue is null)
		{
			return null;
		}

		if (paramValue is JsonElement jsonElement)
		{
			return ConvertJsonElement(jsonElement);
		}

		if (paramValue is JsonArray jsonArray)
		{
			if (jsonArray.Count == 0)
			{
				return Array.Empty<string>();
			}

			return jsonArray[0]?.GetValueKind() switch
			{
				JsonValueKind.True or JsonValueKind.False => jsonArray.Select(element => element!.GetValue<bool>()).ToList(),
				JsonValueKind.Number when jsonArray[0]!.AsValue().TryGetValue(out long _) => jsonArray.Select(element => element!.GetValue<long>()).ToList(),
				JsonValueKind.Number => jsonArray.Select(element => element!.GetValue<double>()).ToList(),
				_ => jsonArray.Select(element => element?.ToString()).ToList(),
			};
		}

		return paramValue;
	}

	/// <summary>
	/// Converts a <see cref="JsonElement"/> parameter value — the shape every value of a dispatched step's
	/// <see cref="Dictionary{TKey, TValue}"/> argument takes — into the CLR value a <see cref="DbParameter"/> binds.
	/// </summary>
	/// <param name="element">The JSON element to convert.</param>
	/// <returns>
	/// The converted value, or <see langword="null"/> for a JSON null. Objects and any other unrecognized kind fall
	/// back to their raw JSON text, which lets a provider bind them to a native JSON column.
	/// </returns>
	private static object? ConvertJsonElement(JsonElement element) => element.ValueKind switch
	{
		JsonValueKind.Null or JsonValueKind.Undefined => null,
		JsonValueKind.True or JsonValueKind.False => element.GetBoolean(),
		JsonValueKind.String => element.GetString(),
		JsonValueKind.Number => element.TryGetInt64(out long integral) ? (object)integral : element.GetDouble(),
		JsonValueKind.Array => ConvertJsonElementArray(element),
		_ => element.GetRawText(),
	};

	/// <summary>
	/// Converts a JSON array <see cref="JsonElement"/> into a strongly-typed list, mirroring the
	/// <see cref="JsonArray"/> branch of <see cref="ConvertParameterType"/> so a dispatched step binds array
	/// parameters exactly as an in-process call does.
	/// </summary>
	/// <param name="element">The JSON array to convert.</param>
	/// <returns>A list whose element type is inferred from the array's first element, or an empty string array.</returns>
	private static object ConvertJsonElementArray(JsonElement element)
	{
		if (element.GetArrayLength() == 0)
		{
			return Array.Empty<string>();
		}

		JsonElement first = element[0];

		return first.ValueKind switch
		{
			JsonValueKind.True or JsonValueKind.False => element.EnumerateArray().Select(item => item.GetBoolean()).ToList(),
			JsonValueKind.Number when first.TryGetInt64(out long _) => element.EnumerateArray().Select(item => item.GetInt64()).ToList(),
			JsonValueKind.Number => element.EnumerateArray().Select(item => item.GetDouble()).ToList(),
			_ => element.EnumerateArray().Select(item => item.ValueKind == JsonValueKind.String ? item.GetString() : item.GetRawText()).ToList(),
		};
	}

	/// <summary>
	/// Converts a single value read from a <see cref="DbDataReader"/> into the JSON node that represents it in a
	/// result set.
	/// </summary>
	/// <param name="value">The raw provider value, which may be <see langword="null"/> or <see cref="DBNull"/>.</param>
	/// <returns>The JSON representation of <paramref name="value"/>, or <see langword="null"/> for a SQL null.</returns>
	/// <remarks>
	/// <para>
	/// The conversion is an explicit type switch rather than a reflection-based serialization call because this
	/// assembly is built AOT-compatible and a provider value's type is only known at run time:
	/// <see cref="JsonSerializer.SerializeToNode(object?, Type, JsonSerializerOptions?)"/> is annotated as
	/// requiring unreferenced and dynamic code. Every branch below resolves to a <see cref="JsonValue"/> factory
	/// overload that is safe under trimming.
	/// </para>
	/// <para>
	/// Binary columns become base64 text and any type outside the switch becomes its invariant-culture string
	/// form, so an unexpected provider type degrades to readable JSON rather than throwing mid-result-set.
	/// </para>
	/// </remarks>
	private static JsonNode? ToJsonNode(object? value) => value switch
	{
		null or DBNull => null,
		bool typed => JsonValue.Create(typed),
		byte typed => JsonValue.Create(typed),
		sbyte typed => JsonValue.Create(typed),
		short typed => JsonValue.Create(typed),
		ushort typed => JsonValue.Create(typed),
		int typed => JsonValue.Create(typed),
		uint typed => JsonValue.Create(typed),
		long typed => JsonValue.Create(typed),
		ulong typed => JsonValue.Create(typed),
		float typed => JsonValue.Create(typed),
		double typed => JsonValue.Create(typed),
		decimal typed => JsonValue.Create(typed),
		char typed => JsonValue.Create(typed),
		string typed => JsonValue.Create(typed),
		Guid typed => JsonValue.Create(typed),
		DateTime typed => JsonValue.Create(typed),
		DateTimeOffset typed => JsonValue.Create(typed),
		byte[] typed => JsonValue.Create(Convert.ToBase64String(typed)),
		JsonElement typed => JsonNode.Parse(typed.GetRawText()),
		_ => JsonValue.Create(Convert.ToString(value, CultureInfo.InvariantCulture)),
	};
}
