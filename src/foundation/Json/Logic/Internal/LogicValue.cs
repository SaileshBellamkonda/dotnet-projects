// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

namespace GoldBull.Json.Logic.Internal;

/// <summary>
/// The kind of a <see cref="LogicValue"/>.
/// </summary>
internal enum LogicKind
{
	/// <summary>The null value.</summary>
	Null = 0,

	/// <summary><see langword="true"/> or <see langword="false"/>.</summary>
	Boolean = 1,

	/// <summary>A number, which may be NaN or an infinity.</summary>
	Number = 2,

	/// <summary>A text.</summary>
	String = 3,

	/// <summary>An array.</summary>
	Array = 4,

	/// <summary>An object.</summary>
	Object = 5,

	/// <summary>An argument that is not there.</summary>
	Undefined = 6,
}

/// <summary>
/// A value while a rule is evaluated. Arrays and objects are read in place and never changed.
/// </summary>
/// <remarks>
/// <para>
/// A number from the data keeps its node, so that it is returned as it was written and is only converted, and refused when it
/// does not fit <see cref="decimal"/>, when an operator reads it.
/// </para>
/// </remarks>
internal readonly struct LogicValue
{
	// A string, a data JsonValue (number), a data JsonArray or JsonObject, or computed or literal items or members.
	private readonly object? _reference;
	private readonly decimal _number;
	private readonly LogicNumericKind _special;

	private LogicValue(LogicKind kind, object? reference, decimal number = 0m, LogicNumericKind special = LogicNumericKind.Finite)
	{
		Kind = kind;
		_reference = reference;
		_number = number;
		_special = special;
	}

	/// <summary>Gets the argument that is not there.</summary>
	/// <value>The undefined value, which no rule can write.</value>
	public static LogicValue Undefined => new(LogicKind.Undefined, null);

	/// <summary>Gets the kind of the value.</summary>
	/// <value>The kind; <see cref="LogicKind.Null"/> for <see langword="default"/>.</value>
	public LogicKind Kind { get; }

	/// <summary>Gets a value indicating whether the value is null or undefined.</summary>
	/// <value><see langword="true"/> for either.</value>
	public bool IsNullish => Kind is LogicKind.Null or LogicKind.Undefined;

	/// <summary>Gets the truth value of a <see cref="LogicKind.Boolean"/>.</summary>
	/// <value>The boolean.</value>
	public bool Boolean => _number != 0m;

	/// <summary>Gets the text of a <see cref="LogicKind.String"/>.</summary>
	/// <value>The text.</value>
	public string Text => (string)_reference!;

	/// <summary>Gets the number of a <see cref="LogicKind.Number"/>.</summary>
	/// <value>The number.</value>
	/// <exception cref="JsonLogicException">Thrown when a data number does not fit <see cref="decimal"/>.</exception>
	public LogicNumeric Numeric
		=> _special != LogicNumericKind.Finite
			? new(0m, _special)
			: _reference is not JsonValue source
				? LogicNumeric.From(_number)
				: LogicNumber.TryRead(source, out decimal number)
					? LogicNumeric.From(number)
					: throw new JsonLogicException("A number in the data is outside the range of the engine.");

	/// <summary>Gets the node a data number was read from.</summary>
	/// <value>The node, or <see langword="null"/> for a number the rule computed or wrote.</value>
	public JsonValue? NumberSource => _reference as JsonValue;

	/// <summary>Gets the number of items or members of an array or object.</summary>
	/// <value>The count.</value>
	public int Count
		=> _reference switch
		{
			LogicValue[] items => items.Length,
			JsonArray array => array.Count,
			JsonObject members => members.Count,
			_ => ((OrderedDictionary<string, LogicValue>)_reference!).Count,
		};

	/// <summary>Gets one item of an array.</summary>
	/// <value>The item.</value>
	/// <param name="index">The zero-based position.</param>
	public LogicValue this[int index]
		=> _reference is JsonArray array ? From(array[index]) : ((LogicValue[])_reference!)[index];

	/// <summary>Gets the members of an object.</summary>
	/// <value>The members, in their order.</value>
	public IEnumerable<KeyValuePair<string, LogicValue>> Members
		=> _reference is JsonObject members
			? members.Select(member => KeyValuePair.Create(member.Key, From(member.Value)))
			: (OrderedDictionary<string, LogicValue>)_reference!;

	public static LogicValue From(bool value)
		=> new(LogicKind.Boolean, null, value ? 1m : 0m);

	public static LogicValue From(decimal value)
		=> new(LogicKind.Number, null, value);

	public static LogicValue From(LogicNumeric value)
		=> value.IsFinite ? From(value.Value) : new(LogicKind.Number, null, 0m, value.Kind);

	public static LogicValue From(string value)
		=> new(LogicKind.String, value);

	public static LogicValue From(LogicValue[] items)
		=> new(LogicKind.Array, items);

	public static LogicValue From(OrderedDictionary<string, LogicValue> members)
		=> new(LogicKind.Object, members);

	/// <summary>
	/// Reads a node. The result refers to the node and does not copy it.
	/// </summary>
	/// <param name="node">The node, or <see langword="null"/> for the null value.</param>
	/// <returns>The value.</returns>
	public static LogicValue From(JsonNode? node)
		=> node switch
		{
			null => default,
			JsonArray array => new(LogicKind.Array, array),
			JsonObject members => new(LogicKind.Object, members),
			_ => FromValue((JsonValue)node),
		};

	/// <summary>
	/// Gets one member of an object.
	/// </summary>
	/// <param name="name">The member name, compared ordinally.</param>
	/// <param name="value">The member, or the null value when there is none.</param>
	/// <returns><see langword="true"/> when the object has the member.</returns>
	public bool TryGetMember(string name, out LogicValue value)
	{
		if (_reference is not JsonObject members)
		{
			return ((OrderedDictionary<string, LogicValue>)_reference!).TryGetValue(name, out value);
		}

		bool found = members.TryGetPropertyValue(name, out JsonNode? node);
		value = From(node);
		return found;
	}

	// A node built in code can hold any CLR type; the ones that do not answer directly are read from their JSON text.
	private static LogicValue FromValue(JsonValue value)
		=> value.GetValueKind() switch
		{
			JsonValueKind.True => From(true),
			JsonValueKind.False => From(false),
			JsonValueKind.Number => new(LogicKind.Number, value),
			JsonValueKind.String => From(value.TryGetValue(out string? text) ? text : JsonNode.Parse(value.ToJsonString())!.GetValue<string>()),
			JsonValueKind.Null => default,
			_ => From(JsonNode.Parse(value.ToJsonString())),
		};
}

/// <summary>
/// Reads the numbers of JSON nodes.
/// </summary>
internal static class LogicNumber
{
	/// <summary>
	/// Reads a number node as <see cref="decimal"/>.
	/// </summary>
	/// <param name="value">A node of kind <see cref="JsonValueKind.Number"/>.</param>
	/// <param name="number">The number.</param>
	/// <returns><see langword="false"/> when the number does not fit <see cref="decimal"/>.</returns>
	public static bool TryRead(JsonValue value, out decimal number)
	{
		if (value.TryGetValue(out number))
		{
			return true;
		}

		try
		{
			return decimal.TryParse(value.ToJsonString(), NumberStyles.Float, CultureInfo.InvariantCulture, out number);
		}
		catch (ArgumentException)
		{
			// NaN and infinity have no JSON text.
			return false;
		}
	}
}
