// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections;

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
	/// A number of JSON is bound as <see cref="ConvertNumber"/> says, so that a fraction keeps its digits. A .NET number that a caller in the same process puts
	/// into the dictionary keeps its type.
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
				JsonValueKind.Number => ConvertNumbers(jsonArray.Select(ElementOf)),
				_ => jsonArray.Select(element => element?.ToString()).ToList(),
			};
		}

		return paramValue;
	}

	/// <summary>
	/// Converts a <see cref="JsonElement"/> parameter value (the shape every value of a dispatched step's
	/// <see cref="Dictionary{TKey, TValue}"/> argument takes) into the CLR value a <see cref="DbParameter"/> binds.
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
		JsonValueKind.Number => ConvertNumber(element),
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
			JsonValueKind.Number => ConvertNumbers(element.EnumerateArray()),
			_ => element.EnumerateArray().Select(item => item.ValueKind == JsonValueKind.String ? item.GetString() : item.GetRawText()).ToList(),
		};
	}

	/// <summary>Converts a JSON number into a <see cref="long"/>, a <see cref="decimal"/> or a <see cref="double"/>.</summary>
	/// <remarks>
	/// A whole number in the range of <see cref="long"/>, written without a period or an exponent, is a <see cref="long"/>. Any other number is a
	/// <see cref="decimal"/>, unless that is further from the number than a <see cref="double"/> is: a number past the range of <see cref="decimal"/>, or one so
	/// small that <see cref="decimal"/> would cut its digits or make it zero, stays a <see cref="double"/>.
	/// </remarks>
	private static object ConvertNumber(JsonElement element)
	{
		if (element.TryGetInt64(out long whole))
		{
			return whole;
		}

		double nearest = element.GetDouble();
		return element.TryGetDecimal(out decimal exact)
			&& double.Parse(exact.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture).Equals(nearest)
				? exact
				: nearest;
	}

	/// <summary>Converts the numbers of a JSON array into a list of one type, the narrowest that holds them all as <see cref="ConvertNumber"/> gives them.</summary>
	private static object ConvertNumbers(IEnumerable<JsonElement> elements)
	{
		List<object> numbers = [.. elements.Select(ConvertNumber)];
		if (numbers.TrueForAll(static number => number is long))
		{
			return numbers.ConvertAll(static number => (long)number);
		}

		return numbers.TrueForAll(static number => number is not double)
			? numbers.ConvertAll(static number => Convert.ToDecimal(number, CultureInfo.InvariantCulture))
			: numbers.ConvertAll(static number => Convert.ToDouble(number, CultureInfo.InvariantCulture));
	}

	/// <summary>Gets a node as the element a dispatched step has, so a step called directly binds what a dispatched one binds.</summary>
	private static JsonElement ElementOf(JsonNode? node)
	{
		if (node is JsonValue value && value.TryGetValue(out JsonElement element))
		{
			return element;
		}

		using JsonDocument document = JsonDocument.Parse(node?.ToJsonString() ?? "null");
		return document.RootElement.Clone();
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
	/// Binary columns become base64 text. An array or another list becomes a JSON array, and a key and value type a JSON object, whose values are converted by
	/// this method. Dates, times, durations and bit strings have the text of <see cref="ValueText"/>, and a <see cref="float"/> or <see cref="double"/> that is
	/// not finite is text. Any type outside the switch becomes its string form under <see cref="ValueText.ProviderCulture"/>, so an unexpected provider type
	/// degrades to readable JSON rather than throwing mid-result-set.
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
		float typed => float.IsFinite(typed) ? JsonValue.Create(typed) : JsonValue.Create(typed.ToString(CultureInfo.InvariantCulture)),
		double typed => double.IsFinite(typed) ? JsonValue.Create(typed) : JsonValue.Create(typed.ToString(CultureInfo.InvariantCulture)),
		decimal typed => JsonValue.Create(typed),
		char typed => JsonValue.Create(typed),
		string typed => JsonValue.Create(typed),
		Guid typed => JsonValue.Create(typed),
		DateTime typed => JsonValue.Create(typed),
		DateTimeOffset typed => JsonValue.Create(typed),
		DateOnly typed => JsonValue.Create(ValueText.Of(typed)),
		TimeOnly typed => JsonValue.Create(ValueText.Of(typed)),
		TimeSpan typed => JsonValue.Create(ValueText.Of(typed)),
		BitArray typed => JsonValue.Create(ValueText.Of(typed)),
		byte[] typed => JsonValue.Create(Convert.ToBase64String(typed)),
		JsonElement typed => JsonNode.Parse(typed.GetRawText()),
		Array { Rank: > 1 } grid => ToJsonArray(grid, grid.GetEnumerator(), dimension: 0),
		IList items => new JsonArray([.. items.Cast<object?>().Select(ToJsonNode)]),
		IDictionary members => ToJsonObject(members),
		_ => JsonValue.Create(TextOfProviderType(value)),
	};

	// The text of a provider type, such as a range of PostgreSQL, reads the current culture
	private static string? TextOfProviderType(object value)
	{
		CultureInfo culture = CultureInfo.CurrentCulture;
		CultureInfo.CurrentCulture = ValueText.ProviderCulture;
		try
		{
			return Convert.ToString(value, ValueText.ProviderCulture);
		}
		finally
		{
			CultureInfo.CurrentCulture = culture;
		}
	}

	private static JsonObject ToJsonObject(IDictionary members)
	{
		JsonObject result = [];
		foreach (DictionaryEntry member in members)
		{
			result.Add(Convert.ToString(member.Key, CultureInfo.InvariantCulture) ?? string.Empty, ToJsonNode(member.Value));
		}

		return result;
	}

	/// <summary>Converts one dimension of an array of several into a JSON array of the dimensions below it.</summary>
	/// <remarks>The cells are taken in the order of the array, the last index fastest, so the lower bounds of the array do not matter.</remarks>
	private static JsonArray ToJsonArray(Array grid, IEnumerator cells, int dimension)
	{
		JsonArray array = [];
		for (int index = 0; index < grid.GetLength(dimension); index++)
		{
			if (dimension < grid.Rank - 1)
			{
				array.Add((JsonNode)ToJsonArray(grid, cells, dimension + 1));
			}
			else
			{
				cells.MoveNext();
				array.Add(ToJsonNode(cells.Current));
			}
		}

		return array;
	}
}
