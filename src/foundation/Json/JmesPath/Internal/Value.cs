// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.JmesPath.Internal;

/// <summary>
/// What a <see cref="Value"/> holds.
/// </summary>
internal enum ValueKind
{
	/// <summary>The JSON value <c>null</c>.</summary>
	Null = 0,

	/// <summary><c>false</c></summary>
	False,

	/// <summary><c>true</c></summary>
	True,

	/// <summary>A number, held as its JSON text.</summary>
	Number,

	/// <summary>A string.</summary>
	String,

	/// <summary>An array.</summary>
	Array,

	/// <summary>An object.</summary>
	Object,
}

/// <summary>
/// A value during an evaluation: either an element of the document or of a literal, or a computed one.
/// </summary>
/// <remarks>
/// <para>
/// A value is immutable. An element is not copied until something reads its items, so a value can stand for a large part of the
/// document. The <see cref="Evaluator"/> reads strings and items, because reading them is work.
/// </para>
/// </remarks>
internal readonly struct Value
{
	private Value(ValueKind kind, object? computed, JsonElement element)
	{
		Kind = kind;
		Computed = computed;
		Element = element;
	}

	/// <summary>
	/// Gets what the value holds.
	/// </summary>
	/// <value>The kind.</value>
	public ValueKind Kind { get; }

	/// <summary>
	/// Gets the data of a computed value.
	/// </summary>
	/// <value>
	/// The text of a string or number, a <see cref="Value"/> array or the entries of an object; <see langword="null"/> for an
	/// element, a boolean and <c>null</c>.
	/// </value>
	public object? Computed { get; }

	/// <summary>
	/// Gets the element of a value that is not computed.
	/// </summary>
	/// <value>The element.</value>
	public JsonElement Element { get; }

	/// <summary>
	/// Gets the JSON value <c>null</c>.
	/// </summary>
	/// <value>The value.</value>
	public static Value Null => default;

	/// <summary>Gets whether this is <c>null</c>.</summary>
	/// <value><see langword="true"/> for <c>null</c>.</value>
	public bool IsNull => Kind is ValueKind.Null;

	/// <summary>Makes a boolean.</summary>
	/// <param name="value">The boolean.</param>
	/// <returns>The value.</returns>
	public static Value Boolean(bool value)
		=> new(value ? ValueKind.True : ValueKind.False, null, default);

	/// <summary>Makes a computed string.</summary>
	/// <param name="text">The string.</param>
	/// <returns>The value.</returns>
	public static Value String(string text)
		=> new(ValueKind.String, text, default);

	/// <summary>Makes a computed number.</summary>
	/// <param name="text">The number as JSON text.</param>
	/// <returns>The value.</returns>
	public static Value Number(string text)
		=> new(ValueKind.Number, text, default);

	/// <summary>Makes a computed array.</summary>
	/// <param name="items">The items, which the value takes over.</param>
	/// <returns>The value.</returns>
	public static Value Array(Value[] items)
		=> new(ValueKind.Array, items, default);

	/// <summary>Makes a computed object.</summary>
	/// <param name="entries">The entries, which the value takes over.</param>
	/// <returns>The value.</returns>
	public static Value Object(OrderedDictionary<string, Value> entries)
		=> new(ValueKind.Object, entries, default);

	/// <summary>Takes an element as a value.</summary>
	/// <param name="element">The element, which must outlive the value.</param>
	/// <returns>The value.</returns>
	public static Value From(JsonElement element)
		=> element.ValueKind switch
		{
			JsonValueKind.Object => new(ValueKind.Object, null, element),
			JsonValueKind.Array => new(ValueKind.Array, null, element),
			JsonValueKind.String => new(ValueKind.String, null, element),
			JsonValueKind.Number => new(ValueKind.Number, null, element),
			JsonValueKind.True => Boolean(true),
			JsonValueKind.False => Boolean(false),
			_ => Null,
		};
}
