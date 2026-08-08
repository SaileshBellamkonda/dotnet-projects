// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Net;
using System.Text;

using GoldBull.TextExtract.Typing;

namespace GoldBull.TextExtract;

/// <summary>
/// The content of one cell of a record: a single text, or, for a <c>collect</c> field, an ordered list of texts.
/// </summary>
/// <remarks>
/// <para>
/// Which of the two a cell holds is decided per record, not per column, so one column of a template-set result may
/// carry lists in some rows and an empty text in others. The default value of the struct is the empty text:
/// <see cref="IsList"/> reports <see langword="false"/>, <see cref="Text"/> is empty and <see cref="Items"/> has no
/// elements. Instances never change after they are created.
/// </para>
/// <para>
/// Two texts are equal when they match character for character (ordinal). Two lists are equal when they hold the same
/// number of items and the items match ordinally position by position. A text and a list are never equal, not even
/// <c>"x"</c> and <c>["x"]</c> or the empty text and the empty list.
/// </para>
/// <para>
/// A cell of a field declared with a type (the <c>as</c> option of a template of format version 2 or later) also carries a typed form of its
/// text: <see cref="Type"/>, <see cref="Canonical"/> and the <c>TryGet</c> methods. <see cref="Text"/> is always the captured text,
/// and equality and hash codes compare texts only, so a typed cell equals a plain text cell with the same text. Only an extraction
/// makes a typed cell: <see cref="FromText"/> and <see cref="FromItems"/> make cells of the type <see cref="FieldType.Text"/>.
/// </para>
/// </remarks>
public readonly struct FieldValue : IEquatable<FieldValue>
{
	private static readonly ReadOnlyCollection<string> _emptyItems = Array.AsReadOnly<string>([]);

	/// <summary>
	/// The only state of the value: a <see cref="string"/> for a text, a <see cref="ReadOnlyCollection{T}"/> of strings for a
	/// list, a <see cref="TypedCell"/> for a text with a typed form, <see langword="null"/> for <c>default</c> (the empty text).
	/// </summary>
	private readonly object? _payload;

	private FieldValue(object payload)
	{
		_payload = payload;
	}

	/// <summary>
	/// Gets a value indicating whether the cell holds a list of texts.
	/// </summary>
	/// <value><see langword="true"/> for a list, <see langword="false"/> for a single text.</value>
	public bool IsList => _payload is ReadOnlyCollection<string>;

	/// <summary>
	/// Gets the single text of the cell.
	/// </summary>
	/// <value>The text when the cell holds a single text; the empty text when it holds a list. Never <see langword="null"/>.</value>
	public string Text => _payload switch
	{
		string text => text,
		TypedCell cell => cell.Text,
		_ => string.Empty,
	};

	/// <summary>
	/// Gets the list of texts of the cell.
	/// </summary>
	/// <value>The items in the order they were collected when the cell holds a list; an empty list when it holds a single text. Never <see langword="null"/>.</value>
	public IReadOnlyList<string> Items => _payload as ReadOnlyCollection<string> ?? _emptyItems;

	/// <summary>
	/// Gets the type of the cell.
	/// </summary>
	/// <value>
	/// The type of the field when the cell holds a text that is valid for it; <see cref="FieldType.Text"/> for a list, an empty
	/// cell, a text that is not valid for the type, a field without a type and a value made by <see cref="FromText"/> or
	/// <see cref="FromItems"/>.
	/// </value>
	public FieldType Type => _payload is TypedCell cell ? cell.Type : FieldType.Text;

	/// <summary>
	/// Gets the canonical text of the cell.
	/// </summary>
	/// <value>
	/// The canonical text of the type for a typed cell (<c>7</c> for <c>007</c> in an <c>int</c> field, <c>aa:bb:cc:dd:ee:ff</c>
	/// for <c>AABB.CCDD.EEFF</c> in a <c>mac</c> field); <see cref="Text"/> for every other cell. Never <see langword="null"/>.
	/// </value>
	public string Canonical => _payload is TypedCell cell ? cell.Canonical : Text;

	/// <summary>
	/// Gets the signed integer of a cell of the type <see cref="FieldType.Int"/>.
	/// </summary>
	/// <param name="value">Receives the value, or zero when the cell has another type.</param>
	/// <returns><see langword="true"/> when the cell is a typed <see cref="FieldType.Int"/>; <see langword="false"/> for any other cell.</returns>
	public bool TryGetInt64(out long value)
	{
		if (_payload is TypedCell { Type: FieldType.Int } cell)
		{
			value = unchecked((long)cell.Low);
			return true;
		}

		value = 0;
		return false;
	}

	/// <summary>
	/// Gets the unsigned integer of a cell of the type <see cref="FieldType.UInt"/> or <see cref="FieldType.Bytes"/>.
	/// </summary>
	/// <param name="value">Receives the value (the number of bytes for a byte count), or zero when the cell has another type.</param>
	/// <returns><see langword="true"/> when the cell is a typed <see cref="FieldType.UInt"/> or <see cref="FieldType.Bytes"/>; <see langword="false"/> for any other cell.</returns>
	public bool TryGetUInt64(out ulong value)
	{
		if (_payload is TypedCell { Type: FieldType.UInt or FieldType.Bytes } cell)
		{
			value = cell.Low;
			return true;
		}

		value = 0;
		return false;
	}

	/// <summary>
	/// Gets the Boolean of a cell of the type <see cref="FieldType.Bool"/>.
	/// </summary>
	/// <param name="value">Receives the value, or <see langword="false"/> when the cell has another type.</param>
	/// <returns><see langword="true"/> when the cell is a typed <see cref="FieldType.Bool"/>; <see langword="false"/> for any other cell.</returns>
	public bool TryGetBoolean(out bool value)
	{
		if (_payload is TypedCell { Type: FieldType.Bool } cell)
		{
			value = cell.Low != 0;
			return true;
		}

		value = false;
		return false;
	}

	/// <summary>
	/// Gets the time span of a cell of the type <see cref="FieldType.Duration"/>.
	/// </summary>
	/// <param name="value">Receives the value, or <see cref="TimeSpan.Zero"/> when the cell has another type.</param>
	/// <returns><see langword="true"/> when the cell is a typed <see cref="FieldType.Duration"/>; <see langword="false"/> for any other cell.</returns>
	public bool TryGetTimeSpan(out TimeSpan value)
	{
		if (_payload is TypedCell { Type: FieldType.Duration } cell)
		{
			value = TimeSpan.FromTicks(unchecked((long)cell.Low));
			return true;
		}

		value = TimeSpan.Zero;
		return false;
	}

	/// <summary>
	/// Gets the address of a cell of the type <see cref="FieldType.IPv4"/> or <see cref="FieldType.IPv6"/>.
	/// </summary>
	/// <param name="value">Receives a new address object, or <see langword="null"/> when the cell has another type.</param>
	/// <returns><see langword="true"/> when the cell is a typed <see cref="FieldType.IPv4"/> or <see cref="FieldType.IPv6"/>; <see langword="false"/> for any other cell.</returns>
	/// <remarks>
	/// <para>
	/// A cell of the type <see cref="FieldType.IPv6"/> gives an IPv6 address also when the address is of the block
	/// <c>::ffff:0:0/96</c>. A cell of the type <see cref="FieldType.Mac"/> has no accessor: its typed form is <see cref="Canonical"/>.
	/// A cell of a prefix type (<see cref="FieldType.Cidr4"/> or <see cref="FieldType.Cidr6"/>) gives no address here, so that a
	/// prefix length is never dropped; <see cref="TryGetPrefix"/> gives both.
	/// </para>
	/// </remarks>
	public bool TryGetAddress([NotNullWhen(true)] out IPAddress? value)
	{
		if (_payload is TypedCell { Type: FieldType.IPv4 or FieldType.IPv6 } cell)
		{
			value = cell.ToAddress();
			return true;
		}

		value = null;
		return false;
	}

	/// <summary>
	/// Gets the number of a cell of the type <see cref="FieldType.Decimal"/>.
	/// </summary>
	/// <param name="value">Receives the number, or zero when the cell has another type.</param>
	/// <returns><see langword="true"/> when the cell is a typed <see cref="FieldType.Decimal"/>; <see langword="false"/> for any other cell.</returns>
	/// <remarks>
	/// <para>
	/// The number has the smallest scale that holds it, whatever zeros the captured text ends in.
	/// </para>
	/// </remarks>
	public bool TryGetDecimal(out decimal value)
	{
		if (_payload is TypedCell { Type: FieldType.Decimal } cell)
		{
			value = cell.ToDecimal();
			return true;
		}

		value = 0;
		return false;
	}

	/// <summary>
	/// Gets the address and the prefix length of a cell of the type <see cref="FieldType.Cidr4"/> or <see cref="FieldType.Cidr6"/>.
	/// </summary>
	/// <param name="address">Receives a new address object, with the host bits as written, or <see langword="null"/> when the cell has another type.</param>
	/// <param name="prefixLength">Receives the prefix length, or zero when the cell has another type.</param>
	/// <returns><see langword="true"/> when the cell is a typed <see cref="FieldType.Cidr4"/> or <see cref="FieldType.Cidr6"/>; <see langword="false"/> for any other cell.</returns>
	public bool TryGetPrefix([NotNullWhen(true)] out IPAddress? address, out int prefixLength)
	{
		if (_payload is TypedCell { Type: FieldType.Cidr4 or FieldType.Cidr6 } cell)
		{
			address = cell.ToAddress();
			prefixLength = cell.PrefixLength;
			return true;
		}

		address = null;
		prefixLength = 0;
		return false;
	}

	/// <summary>
	/// Creates a value that holds a single text.
	/// </summary>
	/// <param name="text">The text; an empty text is allowed.</param>
	/// <returns>A value for which <see cref="IsList"/> is <see langword="false"/> and <see cref="Text"/> is <paramref name="text"/>.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="text"/> is <see langword="null"/>.</exception>
	public static FieldValue FromText(string text)
	{
		ArgumentNullException.ThrowIfNull(text);

		return new FieldValue(text);
	}

	/// <summary>
	/// Creates a value that holds a list of texts, taken from a copy of the given items.
	/// </summary>
	/// <param name="items">The items, in order; the sequence may be empty and an item may be an empty text.</param>
	/// <returns>A value for which <see cref="IsList"/> is <see langword="true"/>; changing <paramref name="items"/> afterwards does not change the value.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="items"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when an item of <paramref name="items"/> is <see langword="null"/>.</exception>
	public static FieldValue FromItems(IReadOnlyList<string> items)
	{
		ArgumentNullException.ThrowIfNull(items);

		string[] copy = new string[items.Count];
		for (int i = 0; i < copy.Length; i++)
		{
			string? item = items[i];
			if (item is null)
			{
				throw new ArgumentException("A list value cannot hold a null item.", nameof(items));
			}

			copy[i] = item;
		}

		return new FieldValue(Array.AsReadOnly(copy));
	}

	/// <summary>
	/// Determines whether this value is the same as another one.
	/// </summary>
	/// <param name="other">The value to compare with.</param>
	/// <returns>
	/// <see langword="true"/> when both values hold a text and the texts match ordinally, or both hold a list and the
	/// lists have the same items in the same order; <see langword="false"/> otherwise, in particular for a text against a
	/// list.
	/// </returns>
	public bool Equals(FieldValue other) => (_payload, other._payload) switch
	{
		(ReadOnlyCollection<string> mine, ReadOnlyCollection<string> theirs) => mine.SequenceEqual(theirs, StringComparer.Ordinal),
		(ReadOnlyCollection<string>, _) or (_, ReadOnlyCollection<string>) => false,
		_ => string.Equals(Text, other.Text, StringComparison.Ordinal),
	};

	/// <inheritdoc/>
	public override bool Equals(object? obj) => obj is FieldValue other && Equals(other);

	/// <inheritdoc/>
	public override int GetHashCode()
	{
		if (_payload is not ReadOnlyCollection<string> items)
		{
			return Text.GetHashCode(StringComparison.Ordinal);
		}

		HashCode hash = new();
		foreach (string item in items)
		{
			hash.Add(item, StringComparer.Ordinal);
		}

		return hash.ToHashCode();
	}

	/// <summary>
	/// Determines whether two values are the same.
	/// </summary>
	/// <param name="left">The first value.</param>
	/// <param name="right">The second value.</param>
	/// <returns><see langword="true"/> when <see cref="Equals(FieldValue)"/> holds for the two values.</returns>
	public static bool operator ==(FieldValue left, FieldValue right) => left.Equals(right);

	/// <summary>
	/// Determines whether two values are different.
	/// </summary>
	/// <param name="left">The first value.</param>
	/// <param name="right">The second value.</param>
	/// <returns><see langword="true"/> when <see cref="Equals(FieldValue)"/> does not hold for the two values.</returns>
	public static bool operator !=(FieldValue left, FieldValue right) => !left.Equals(right);

	/// <summary>
	/// Returns a readable form of the value, meant for debugging.
	/// </summary>
	/// <returns>
	/// The text itself when the cell holds a single text. For a list, the items between square brackets, each in double
	/// quotes and separated by a comma and a space; a backslash or double quote inside an item gets a backslash in front
	/// of it, as in <c>["a", "b"]</c> or <c>[]</c>.
	/// </returns>
	public override string ToString()
	{
		if (_payload is not ReadOnlyCollection<string> items)
		{
			return Text;
		}

		StringBuilder builder = new();
		AppendList(builder, items);
		return builder.ToString();
	}

	/// <summary>
	/// Creates a list value that keeps the given array as its storage, without copying it.
	/// </summary>
	/// <param name="items">The items; the caller must not change the array afterwards.</param>
	/// <returns>A list <see cref="FieldValue"/>.</returns>
	internal static FieldValue FromOwnedItems(string[] items) => new(Array.AsReadOnly(items));

	/// <summary>
	/// Creates a value that holds a text together with its typed form.
	/// </summary>
	/// <param name="cell">The typed form of the text.</param>
	/// <returns>A single-text <see cref="FieldValue"/> whose <see cref="Text"/> is the captured text of <paramref name="cell"/>.</returns>
	internal static FieldValue FromTypedCell(TypedCell cell) => new(cell);

	/// <summary>
	/// Appends the value in the form used by record debugging: a text in double quotes, a list in brackets.
	/// </summary>
	/// <param name="builder">The builder that receives the text.</param>
	internal void AppendQuoted(StringBuilder builder)
	{
		if (_payload is ReadOnlyCollection<string> items)
		{
			AppendList(builder, items);
		}
		else
		{
			AppendQuotedText(builder, Text);
		}
	}

	private static void AppendList(StringBuilder builder, ReadOnlyCollection<string> items)
	{
		_ = builder.Append('[');
		for (int i = 0; i < items.Count; i++)
		{
			if (i > 0)
			{
				_ = builder.Append(", ");
			}

			AppendQuotedText(builder, items[i]);
		}

		_ = builder.Append(']');
	}

	private static void AppendQuotedText(StringBuilder builder, string text)
	{
		_ = builder.Append('"');
		foreach (char c in text)
		{
			if (c is '\\' or '"')
			{
				_ = builder.Append('\\');
			}

			_ = builder.Append(c);
		}

		_ = builder.Append('"');
	}
}
