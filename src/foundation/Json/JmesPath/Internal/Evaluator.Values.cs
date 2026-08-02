// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

namespace GoldBull.Json.JmesPath.Internal;

/// <content>
/// Reading values: strings, items, entries, truth, equality and order.
/// </content>
internal sealed partial class Evaluator
{
	/// <summary>
	/// Gets the characters of a string, or the JSON text of a number.
	/// </summary>
	/// <param name="value">A string or a number.</param>
	/// <returns>The text.</returns>
	/// <exception cref="JmesPathException">Thrown when the string holds an unpaired surrogate or the work limit is exceeded.</exception>
	public string Text(Value value)
	{
		string text = value.Computed as string
			?? (value.Kind is ValueKind.Number ? value.Element.GetRawText() : Decode(value.Element));

		// Reading is cheap next to producing, but a long string that is read again and again must still count.
		Charge(text.Length / 64);
		return text;
	}

	/// <summary>
	/// Gets the items of an array.
	/// </summary>
	/// <param name="array">An array.</param>
	/// <returns>The items, which the caller must not change.</returns>
	/// <exception cref="JmesPathException">Thrown when the work limit is exceeded.</exception>
	public Value[] Items(Value array)
	{
		if (array.Computed is Value[] computed)
		{
			Charge(computed.Length);
			return computed;
		}

		int count = array.Element.GetArrayLength();
		Charge(count);
		Value[] items = new Value[count];
		int index = 0;
		foreach (JsonElement item in array.Element.EnumerateArray())
		{
			items[index++] = Value.From(item);
		}

		return items;
	}

	/// <summary>
	/// Gets the properties of an object in document order; of two equal keys the last one wins.
	/// </summary>
	/// <param name="value">An object.</param>
	/// <returns>The entries, which the caller must not change.</returns>
	/// <exception cref="JmesPathException">Thrown when a key holds an unpaired surrogate or the work limit is exceeded.</exception>
	public OrderedDictionary<string, Value> Entries(Value value)
	{
		if (value.Computed is OrderedDictionary<string, Value> computed)
		{
			Charge(computed.Count);
			return computed;
		}

		OrderedDictionary<string, Value> entries = new(StringComparer.Ordinal);
		foreach (JsonProperty property in value.Element.EnumerateObject())
		{
			Charge(1);
			entries[Name(property)] = Value.From(property.Value);
		}

		return entries;
	}

	/// <summary>
	/// Determines whether a value counts as true: everything but <c>false</c>, <c>null</c> and an empty string, array or object.
	/// </summary>
	/// <param name="value">The value.</param>
	/// <returns><see langword="true"/> when the value counts as true.</returns>
	public static bool IsTruthy(Value value)
		=> value.Kind switch
		{
			ValueKind.Null or ValueKind.False => false,
			ValueKind.String => value.Computed is string text ? text.Length > 0 : !value.Element.ValueEquals(string.Empty),
			ValueKind.Array => value.Computed is Value[] items ? items.Length > 0 : value.Element.GetArrayLength() > 0,
			ValueKind.Object => value.Computed is OrderedDictionary<string, Value> entries
				? entries.Count > 0
				: value.Element.EnumerateObject().MoveNext(),
			_ => true,
		};

	/// <summary>
	/// Determines whether two values are equal: of one type, numbers by their value and arrays and objects by their content.
	/// </summary>
	/// <param name="left">The one value.</param>
	/// <param name="right">The other value.</param>
	/// <returns><see langword="true"/> when they are equal.</returns>
	/// <exception cref="JmesPathException">Thrown when the evaluation fails or exceeds a limit.</exception>
	public bool AreEqual(Value left, Value right)
		=> AreEqual(left, right, 0);

	/// <summary>
	/// Orders two strings by their code points.
	/// </summary>
	/// <param name="left">The one string.</param>
	/// <param name="right">The other string.</param>
	/// <returns>A negative number, zero or a positive number as <paramref name="left"/> is less, equal or greater.</returns>
	public static int CompareCodePoints(string left, string right)
	{
		int common = left.AsSpan().CommonPrefixLength(right);
		if (common == left.Length || common == right.Length)
		{
			return left.Length.CompareTo(right.Length);
		}

		return Rank(left[common]).CompareTo(Rank(right[common]));

		// A surrogate stands for a code point above U+FFFF, so it ranks above the code units that follow the surrogates.
		static int Rank(char unit)
			=> unit >= '' ? unit - 0x800 : unit >= '\uD800' ? unit + 0x2000 : unit;
	}

	/// <summary>
	/// Checks that a walk into a value may go one level further down.
	/// </summary>
	/// <param name="depth">The number of arrays and objects around the value.</param>
	/// <exception cref="JmesPathException">Thrown when the value is nested too deeply.</exception>
	public void Descend(int depth)
	{
		if (depth >= MaxValueDepth || !RuntimeHelpers.TryEnsureSufficientExecutionStack())
		{
			throw JmesPathErrors.Limit("A value is nested too deeply.");
		}
	}

	private bool AreEqual(Value left, Value right, int depth)
	{
		Charge(1);
		if (left.Kind != right.Kind)
		{
			return false;
		}

		switch (left.Kind)
		{
			case ValueKind.Number:
				return JsonNumber.Compare(Text(left), Text(right)) == 0;
			case ValueKind.String:
				return string.Equals(Text(left), Text(right), StringComparison.Ordinal);
			case ValueKind.Array:
				Descend(depth);
				Value[] items = Items(left);
				Value[] others = Items(right);
				bool same = items.Length == others.Length;
				for (int index = 0; same && index < items.Length; index++)
				{
					same = AreEqual(items[index], others[index], depth + 1);
				}

				return same;
			case ValueKind.Object:
				Descend(depth);
				OrderedDictionary<string, Value> entries = Entries(left);
				OrderedDictionary<string, Value> expected = Entries(right);
				return entries.Count == expected.Count
					&& entries.All(entry => expected.TryGetValue(entry.Key, out Value value) && AreEqual(entry.Value, value, depth + 1));
			default:
				return true;
		}
	}

	/// <summary>The properties or items a document lookup passes in the time of one unit of work.</summary>
	private const int LOOKUP_STEPS_PER_UNIT = 8;

	private Value Property(Value current, string name)
	{
		if (current.Kind is not ValueKind.Object)
		{
			return Value.Null;
		}

		if (current.Computed is OrderedDictionary<string, Value> entries)
		{
			return entries.TryGetValue(name, out Value value) ? value : Value.Null;
		}

		// The lookup in a document reads its properties one by one.
		Charge(current.Element.GetPropertyCount() / LOOKUP_STEPS_PER_UNIT);
		try
		{
			return current.Element.TryGetProperty(name, out JsonElement property) ? Value.From(property) : Value.Null;
		}
		catch (InvalidOperationException exception)
		{
			throw Unpaired(exception);
		}
	}

	private Value Element(Value current, int index)
	{
		if (current.Kind is not ValueKind.Array)
		{
			return Value.Null;
		}

		Value[]? items = current.Computed as Value[];
		int count = items?.Length ?? current.Element.GetArrayLength();
		int position = index < 0 ? count + index : index;
		if (position < 0 || position >= count)
		{
			return Value.Null;
		}

		// The lookup in a document skips the items before the position one by one.
		Charge(items is null ? position / LOOKUP_STEPS_PER_UNIT : 0);
		return items is null ? Value.From(current.Element[position]) : items[position];
	}

	/// <summary>
	/// Decodes a string element. JSON may escape a surrogate without its pair, which is no string.
	/// </summary>
	private static string Decode(JsonElement element)
	{
		try
		{
			return element.GetString()!;
		}
		catch (InvalidOperationException exception)
		{
			throw Unpaired(exception);
		}
	}

	private static string Name(JsonProperty property)
	{
		try
		{
			return property.Name;
		}
		catch (InvalidOperationException exception)
		{
			throw Unpaired(exception);
		}
	}

	private static JmesPathException Unpaired(InvalidOperationException exception)
		=> JmesPathErrors.InvalidValue("A string holds a surrogate without its pair.", exception);
}
