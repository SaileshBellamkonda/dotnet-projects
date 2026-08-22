// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DTFx.Core.Internal;

/// <summary>
/// A <see cref="TypelessJsonDataConverter"/> that reads the argument array of an activity request without date parsing, so a string that looks like a date stays the exact text it was written with.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why:</b> the upstream converter reads with <see cref="DateParseHandling.DateTime"/>. The argument array is first read into <see cref="JToken"/> values and only then bound to the parameter types, so a string argument whose whole value looks like a date (<c>2026-01-01T10:00:00+05:30</c>) has already become a date token by the time it is bound back to <see cref="string"/>, and arrives rewritten (<c>01/01/2026 04:30:00</c>). Reading the array with <see cref="DateParseHandling.None"/> keeps every literal verbatim, and binding to a <see cref="DateTime"/> or <see cref="DateTimeOffset"/> parameter still parses the text.
/// </para>
/// <para>
/// <b>Scope:</b> only the <c>JToken[]</c> read (the argument array) is changed. Every other read, and every write, is the upstream behaviour. <see cref="InternalMethodTaskActivity"/> installs this converter into the base activity's binder.
/// </para>
/// </remarks>
/// <seealso cref="InternalMethodTaskActivity"/>
internal sealed class VerbatimDateJsonDataConverter : TypelessJsonDataConverter
{
	/// <summary>
	/// Reads a JSON array into its elements without date parsing.
	/// </summary>
	/// <param name="json">The JSON text of an array.</param>
	/// <returns>The elements of the array, each an independent token that holds date-shaped strings as strings.</returns>
	/// <exception cref="JsonReaderException">Thrown when <paramref name="json"/> is not valid JSON or ends before the array is closed.</exception>
	/// <exception cref="InvalidOperationException">Thrown when <paramref name="json"/> is not a JSON array.</exception>
	internal static JToken[] ReadArray(string json)
	{
		ArgumentNullException.ThrowIfNull(json);

		using JsonTextReader reader = CreateReader(json);
		if (!reader.Read() || reader.TokenType != JsonToken.StartArray)
		{
			throw new InvalidOperationException("The activity input is not a JSON array.");
		}

		List<JToken> elements = [];
		while (reader.Read() && reader.TokenType != JsonToken.EndArray)
		{
			elements.Add(JToken.Load(reader));
		}

		// A truncated text ends the reader without an error, so the missing closing bracket is checked here.
		return reader.TokenType == JsonToken.EndArray
			? [.. elements]
			: throw new JsonReaderException("Unexpected end of content while reading the activity input array.");
	}

	/// <inheritdoc/>
	/// <remarks>
	/// For <c>JToken[]</c> a JSON array is read verbatim (see the type remarks); any other type, and any other JSON shape, goes to the upstream converter unchanged.
	/// </remarks>
	public override object Deserialize(string data, Type objectType)
	{
		ArgumentNullException.ThrowIfNull(objectType);

		if (objectType == typeof(JToken[]) && StartsWithArray(data))
		{
			return ReadArray(data);
		}

		return base.Deserialize(data, objectType);
	}

	private static bool StartsWithArray(string? json)
	{
		if (string.IsNullOrWhiteSpace(json))
		{
			return false;
		}

		using JsonTextReader reader = CreateReader(json);
		return reader.Read() && reader.TokenType == JsonToken.StartArray;
	}

	private static JsonTextReader CreateReader(string json)
		=> new(new StringReader(json)) { DateParseHandling = DateParseHandling.None };
}
