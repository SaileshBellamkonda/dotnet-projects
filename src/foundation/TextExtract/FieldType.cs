// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract;

/// <summary>
/// Specifies the type of a field: the type its value is converted to, or <see cref="Text"/> when it has none.
/// </summary>
/// <remarks>
/// <para>
/// A field of a template of format version 2 or later declares a type with the <c>as</c> option word (for example <c>as int</c>).
/// The words <c>decimal</c>, <c>cidr4</c> and <c>cidr6</c>, and the wider spellings of <see cref="Mac"/>, <see cref="Duration"/>
/// and <see cref="Bytes"/>, belong to format version 3. A field without <c>as</c>, and every field of a format version 1
/// template, has the type <see cref="Text"/>: its value is the captured text.
/// </para>
/// <para>
/// The type of a cell is not always the type of its field: a cell that is empty, a cell whose text is not valid for the type
/// (unless the extraction is strict) and a list have the type <see cref="Text"/>. The captured text is always kept beside the
/// typed value.
/// </para>
/// </remarks>
public enum FieldType
{
	/// <summary>
	/// The value has no typed form: it is the captured text.
	/// </summary>
	Text = 0,

	/// <summary>
	/// A signed 64-bit integer, written with an optional sign and ASCII digits.
	/// </summary>
	[SuppressMessage("Naming", "CA1720:Identifier contains type name", Justification = "The member names the template type word 'int' of the format; the name is part of the public contract of the format.")]
	Int = 1,

	/// <summary>
	/// An unsigned 64-bit integer, written with ASCII digits and no sign.
	/// </summary>
	[SuppressMessage("Naming", "CA1720:Identifier contains type name", Justification = "The member names the template type word 'uint' of the format; the name is part of the public contract of the format.")]
	UInt = 2,

	/// <summary>
	/// A Boolean, written as <c>true</c>, <c>false</c>, <c>yes</c>, <c>no</c>, <c>on</c>, <c>off</c>, <c>enabled</c> or
	/// <c>disabled</c> in either case.
	/// </summary>
	Bool = 3,

	/// <summary>
	/// An IPv4 address, written as four decimal octets separated by dots.
	/// </summary>
	IPv4 = 4,

	/// <summary>
	/// An IPv6 address, written in a form of RFC 4291 section 2.2 without a zone or a prefix length.
	/// </summary>
	IPv6 = 5,

	/// <summary>
	/// A 48-bit hardware address, written as six pairs of hexadecimal digits or three groups of four with dots; format version 3
	/// also accepts three groups of four with <c>-</c>.
	/// </summary>
	Mac = 6,

	/// <summary>
	/// A time span, written in the clock form <c>H:MM:SS</c> or as unit pairs such as <c>1w2d</c> and <c>5m30s</c>; format version 3
	/// also accepts words such as <c>1 week, 2 days, 3 hours</c>.
	/// </summary>
	Duration = 7,

	/// <summary>
	/// A byte count, written as ASCII digits with an optional unit such as <c>KB</c> or <c>MiB</c>; format version 3 also accepts a
	/// fraction of at most three digits before a unit, such as <c>1.5G</c>.
	/// </summary>
	Bytes = 8,

	/// <summary>
	/// A decimal number that a <see cref="decimal"/> holds exactly, written with an optional sign, digits and an optional fraction
	/// (format version 3).
	/// </summary>
	[SuppressMessage("Naming", "CA1720:Identifier contains type name", Justification = "The member names the template type word 'decimal' of the format; the name is part of the public contract of the format.")]
	Decimal = 9,

	/// <summary>
	/// An IPv4 prefix: an IPv4 address, a <c>/</c> and a prefix length from 0 to 32 (format version 3).
	/// </summary>
	Cidr4 = 10,

	/// <summary>
	/// An IPv6 prefix: an IPv6 address, a <c>/</c> and a prefix length from 0 to 128 (format version 3).
	/// </summary>
	Cidr6 = 11,
}
