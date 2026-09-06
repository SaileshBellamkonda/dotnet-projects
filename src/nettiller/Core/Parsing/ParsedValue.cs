// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Parsing;

/// <summary>
/// The typed form of one column of a <see cref="ParsedRecord"/>: a number, a flag, a canonical text, or nothing.
/// </summary>
/// <remarks>
/// <para>
/// A value holds one of four typed forms (<see cref="ParsedValueKind.Text"/>, <see cref="ParsedValueKind.Integer"/>, <see cref="ParsedValueKind.UnsignedInteger"/> and <see cref="ParsedValueKind.Boolean"/>) or
/// none: <see cref="Absent"/> says that the column is typed and the record has no typed value for it (the cell is empty or its text is not valid for the type). The default of the struct is
/// <see cref="Absent"/>. The struct knows nothing of the parser that made it and holds no JSON node, so a record that carries values can be kept and presented again and again.
/// </para>
/// <para>
/// Two values are equal when they have the same kind and the same content; the same number as an integer, an unsigned integer, a flag or a text is four different values. The text of a value is compared
/// ordinally. <see cref="ToString"/> names the kind and never the content, because a value comes from a line of device output.
/// </para>
/// </remarks>
public readonly struct ParsedValue : IEquatable<ParsedValue>
{
	private readonly string? _text;
	private readonly ulong _bits;

	private ParsedValue(ParsedValueKind kind, string? text, ulong bits)
	{
		Kind = kind;
		_text = text;
		_bits = bits;
	}

	/// <summary>
	/// Gets the kind of the value.
	/// </summary>
	/// <value>The typed form that the value holds; <see cref="ParsedValueKind.None"/> for <see cref="Absent"/> and for a default value.</value>
	public ParsedValueKind Kind { get; }

	/// <summary>
	/// Gets the value of a typed column that has no typed value in a record.
	/// </summary>
	/// <value>A value of the kind <see cref="ParsedValueKind.None"/>; it equals <see langword="default"/>.</value>
	public static ParsedValue Absent => default;

	/// <summary>
	/// Creates a value that holds the canonical text of a typed value.
	/// </summary>
	/// <param name="canonicalText">The canonical text, for example <c>aa:bb:cc:dd:ee:ff</c>; the empty text is allowed.</param>
	/// <returns>A value of the kind <see cref="ParsedValueKind.Text"/>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="canonicalText"/> is <see langword="null"/>.</exception>
	public static ParsedValue FromText(string canonicalText)
	{
		ArgumentNullException.ThrowIfNull(canonicalText);

		return new ParsedValue(ParsedValueKind.Text, canonicalText, 0);
	}

	/// <summary>
	/// Creates a value that holds a signed integer.
	/// </summary>
	/// <param name="value">The number.</param>
	/// <returns>A value of the kind <see cref="ParsedValueKind.Integer"/>.</returns>
	public static ParsedValue FromInteger(long value) => new(ParsedValueKind.Integer, null, unchecked((ulong)value));

	/// <summary>
	/// Creates a value that holds an unsigned integer.
	/// </summary>
	/// <param name="value">The number.</param>
	/// <returns>A value of the kind <see cref="ParsedValueKind.UnsignedInteger"/>.</returns>
	public static ParsedValue FromUnsignedInteger(ulong value) => new(ParsedValueKind.UnsignedInteger, null, value);

	/// <summary>
	/// Creates a value that holds a Boolean.
	/// </summary>
	/// <param name="value">The flag.</param>
	/// <returns>A value of the kind <see cref="ParsedValueKind.Boolean"/>.</returns>
	public static ParsedValue FromBoolean(bool value) => new(ParsedValueKind.Boolean, null, value ? 1UL : 0UL);

	/// <summary>
	/// Gets the canonical text of a value of the kind <see cref="ParsedValueKind.Text"/>.
	/// </summary>
	/// <param name="value">Receives the text, or the empty text when the value has another kind.</param>
	/// <returns><see langword="true"/> when the value is a text; <see langword="false"/> for any other kind.</returns>
	public bool TryGetText(out string value)
	{
		// Only a value of the kind Text holds a text.
		if (_text is not null)
		{
			value = _text;
			return true;
		}

		value = string.Empty;
		return false;
	}

	/// <summary>
	/// Gets the number of a value of the kind <see cref="ParsedValueKind.Integer"/>.
	/// </summary>
	/// <param name="value">Receives the number, or zero when the value has another kind.</param>
	/// <returns><see langword="true"/> when the value is a signed integer; <see langword="false"/> for any other kind.</returns>
	public bool TryGetInteger(out long value)
	{
		if (Kind == ParsedValueKind.Integer)
		{
			value = unchecked((long)_bits);
			return true;
		}

		value = 0;
		return false;
	}

	/// <summary>
	/// Gets the number of a value of the kind <see cref="ParsedValueKind.UnsignedInteger"/>.
	/// </summary>
	/// <param name="value">Receives the number, or zero when the value has another kind.</param>
	/// <returns><see langword="true"/> when the value is an unsigned integer; <see langword="false"/> for any other kind.</returns>
	public bool TryGetUnsignedInteger(out ulong value)
	{
		if (Kind == ParsedValueKind.UnsignedInteger)
		{
			value = _bits;
			return true;
		}

		value = 0;
		return false;
	}

	/// <summary>
	/// Gets the flag of a value of the kind <see cref="ParsedValueKind.Boolean"/>.
	/// </summary>
	/// <param name="value">Receives the flag, or <see langword="false"/> when the value has another kind.</param>
	/// <returns><see langword="true"/> when the value is a Boolean; <see langword="false"/> for any other kind.</returns>
	public bool TryGetBoolean(out bool value)
	{
		if (Kind == ParsedValueKind.Boolean)
		{
			value = _bits != 0;
			return true;
		}

		value = false;
		return false;
	}

	/// <summary>
	/// Determines whether this value equals another value.
	/// </summary>
	/// <param name="other">The other value.</param>
	/// <returns><see langword="true"/> when both have the same kind and the same content; otherwise <see langword="false"/>.</returns>
	public bool Equals(ParsedValue other) =>
		Kind == other.Kind && _bits == other._bits && string.Equals(_text, other._text, StringComparison.Ordinal);

	/// <summary>
	/// Determines whether this value equals an object.
	/// </summary>
	/// <param name="obj">The object.</param>
	/// <returns><see langword="true"/> when <paramref name="obj"/> is a <see cref="ParsedValue"/> that equals this value; otherwise <see langword="false"/>.</returns>
	public override bool Equals(object? obj) => obj is ParsedValue other && Equals(other);

	/// <summary>
	/// Gets a hash code for the value.
	/// </summary>
	/// <returns>A hash code that is the same for equal values.</returns>
	public override int GetHashCode() => HashCode.Combine(Kind, _bits, _text);

	/// <summary>
	/// Gets the name of the kind of the value.
	/// </summary>
	/// <returns><c>Absent</c>, <c>Text</c>, <c>Integer</c>, <c>UnsignedInteger</c> or <c>Boolean</c>; never the content.</returns>
	public override string ToString() => Kind switch
	{
		ParsedValueKind.Text => nameof(ParsedValueKind.Text),
		ParsedValueKind.Integer => nameof(ParsedValueKind.Integer),
		ParsedValueKind.UnsignedInteger => nameof(ParsedValueKind.UnsignedInteger),
		ParsedValueKind.Boolean => nameof(ParsedValueKind.Boolean),
		_ => nameof(Absent),
	};

	/// <summary>
	/// Determines whether two values are equal.
	/// </summary>
	/// <param name="left">The first value.</param>
	/// <param name="right">The second value.</param>
	/// <returns><see langword="true"/> when the values are equal; otherwise <see langword="false"/>.</returns>
	public static bool operator ==(ParsedValue left, ParsedValue right) => left.Equals(right);

	/// <summary>
	/// Determines whether two values differ.
	/// </summary>
	/// <param name="left">The first value.</param>
	/// <param name="right">The second value.</param>
	/// <returns><see langword="true"/> when the values are not equal; otherwise <see langword="false"/>.</returns>
	public static bool operator !=(ParsedValue left, ParsedValue right) => !left.Equals(right);
}
