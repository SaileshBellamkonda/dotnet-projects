// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Newtonsoft.Json;

namespace GoldBull.DTFx.Activities.Data.Internal;

/// <summary>
/// Converts the values of the command parameters of the database activities to the types handed to the database provider.
/// </summary>
/// <remarks>
/// <para>
/// The arguments of an activity are JSON, which has no date type, and the activity binder keeps a date-shaped string as the string it was written as. A parameter typed as <see cref="object"/> therefore arrives as text. When date parsing is on, this class restores the <see cref="DateTime"/> that the framework delivered before the binder kept argument text verbatim, so a typed timestamp parameter keeps working.
/// </para>
/// <para>
/// Recognition is delegated to the JSON reader of Newtonsoft.Json with <see cref="DateParseHandling.DateTime"/> and <see cref="DateTimeZoneHandling.Utc"/>, the settings of the framework's data converter, so exactly the same strings are recognised as before (ISO 8601 such as <c>2026-01-01T10:00:00+05:30</c>, and the Microsoft form <c>/Date(1767225600000)/</c>) and the result is always <see cref="DateTimeKind.Utc"/>.
/// </para>
/// <para>
/// A text value that merely looks like a date is converted as well, exactly as it was before; the conversion can be switched off with <see cref="DatabaseOptions.ParseDateParameters"/>.
/// </para>
/// </remarks>
internal static class DatabaseParameterConverter
{
	/// <summary>
	/// The length below which no string can be a date in either recognised form, so the reader need not be consulted.
	/// </summary>
	private const int MIN_DATE_TEXT_LENGTH = 9;

	/// <summary>
	/// Converts a parameter value to the type handed to the database provider.
	/// </summary>
	/// <param name="paramValue">The parameter value as the activity binder produced it.</param>
	/// <param name="parseDates">Whether date-shaped text is converted to <see cref="DateTime"/>.</param>
	/// <returns>
	/// The converted value, or <see langword="null"/> when <paramref name="paramValue"/> is <see langword="null"/>.
	/// </returns>
	/// <remarks>
	/// <list type="bullet">
	///   <item>A <see cref="string"/> that is date-shaped becomes a <see cref="DateTime"/> of <see cref="DateTimeKind.Utc"/>; any other string is returned unchanged.</item>
	///   <item>An empty <see cref="JArray"/> becomes an empty <see cref="string"/> array.</item>
	///   <item>A <see cref="JArray"/> becomes a <see cref="List{T}"/> whose element type is the one type its non-null elements share. An array that holds elements of different types, only JSON nulls, or a JSON null among value-typed elements (a list of numbers cannot hold a null) becomes a <see cref="List{T}"/> of <see cref="object"/>. When every element is a date-shaped string the elements are converted first, so the list is a <see cref="List{T}"/> of <see cref="DateTime"/>; an array that mixes date-shaped and other text keeps all of it as text.</item>
	///   <item>Every other value (numbers, booleans, objects) is returned unchanged.</item>
	/// </list>
	/// </remarks>
	internal static object? Convert(object? paramValue, bool parseDates)
	{
		if (paramValue is null)
		{
			return null;
		}

		if (paramValue is string text)
		{
			return parseDates ? ParseDate(text) : text;
		}

		if (paramValue is JArray jArray)
		{
			if (jArray.Count == 0)
			{
				string[] emptyArray = [];
				return emptyArray;
			}

			JArray elements = parseDates ? ConvertDateArray(jArray) : jArray;
			Type listGenericType = typeof(List<>).MakeGenericType(GetElementType(elements));
			return elements.ToObject(listGenericType);
		}

		return paramValue;
	}

	/// <summary>
	/// Chooses the element type of the list an array is converted to.
	/// </summary>
	/// <param name="elements">The non-empty array.</param>
	/// <returns>
	/// The one type all non-null elements have, when the list can hold every element in it; otherwise <see cref="object"/>.
	/// </returns>
	/// <remarks>
	/// A list of a value type cannot hold a JSON null, and a list of one type cannot hold elements of another, so an array with either falls back to a list of <see cref="object"/>.
	/// </remarks>
	private static Type GetElementType(JArray elements)
	{
		Type? commonType = null;
		bool hasNull = false;
		foreach (JToken token in elements)
		{
			object? value = token.ToObject<object>();
			if (value is null)
			{
				hasNull = true;
				continue;
			}

			Type type = value.GetType();
			if (commonType is null)
			{
				commonType = type;
			}
			else if (commonType != type)
			{
				return typeof(object);
			}
		}

		return commonType is not null && !(hasNull && commonType.IsValueType) ? commonType : typeof(object);
	}

	/// <summary>
	/// Converts text to a <see cref="DateTime"/> when the JSON reader recognises it as a date.
	/// </summary>
	/// <param name="text">The text to inspect.</param>
	/// <returns>The <see cref="DateTime"/> (<see cref="DateTimeKind.Utc"/>) when <paramref name="text"/> is date-shaped; otherwise <paramref name="text"/> itself.</returns>
	private static object ParseDate(string text)
	{
		if (text.Length < MIN_DATE_TEXT_LENGTH)
		{
			return text;
		}

		return TryParseDate(text, out DateTime date) ? date : text;
	}

	/// <summary>
	/// Reads the text through a JSON reader that parses dates, the way the framework's data converter does.
	/// </summary>
	/// <param name="text">The text to inspect.</param>
	/// <param name="date">The date, in UTC, when the text is date-shaped.</param>
	/// <returns><see langword="true"/> when the reader recognised <paramref name="text"/> as a date.</returns>
	private static bool TryParseDate(string text, out DateTime date)
	{
		using StringReader stringReader = new(JsonConvert.ToString(text));
		using JsonTextReader reader = new(stringReader)
		{
			DateParseHandling = DateParseHandling.DateTime,
			DateTimeZoneHandling = DateTimeZoneHandling.Utc
		};

		if (reader.Read() && reader.Value is DateTime parsed)
		{
			date = parsed;
			return true;
		}

		date = default;
		return false;
	}

	/// <summary>
	/// Returns a copy of the array in which every element is a <see cref="DateTime"/>, when every element is a date-shaped string; otherwise the array itself.
	/// </summary>
	/// <param name="array">The non-empty array.</param>
	/// <returns>The converted copy, or <paramref name="array"/> when it holds anything that is not a date-shaped string.</returns>
	/// <remarks>
	/// All or nothing: converting only some elements would give a list of the first element's type that cannot hold the others, or would turn text into a culture-formatted date string.
	/// </remarks>
	private static JArray ConvertDateArray(JArray array)
	{
		List<DateTime> dates = new(array.Count);
		foreach (JToken token in array)
		{
			if (token is not JValue { Type: JTokenType.String, Value: string text }
				|| text.Length < MIN_DATE_TEXT_LENGTH
				|| !TryParseDate(text, out DateTime date))
			{
				return array;
			}

			dates.Add(date);
		}

		return [.. dates];
	}
}
