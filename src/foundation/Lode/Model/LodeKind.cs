// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Model;

/// <summary>
/// The kind of a <see cref="LodeNode"/>.
/// </summary>
/// <remarks>
/// <para>
/// Every value has exactly one.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1720:Identifiers should not contain type names", Justification = "The names are the value kinds of the language.")]
public enum LodeKind
{
	/// <summary>No content.</summary>
	Null = 0,

	/// <summary>True or false.</summary>
	Boolean = 1,

	/// <summary>A whole number of any size.</summary>
	Integer = 2,

	/// <summary>A decimal number with its digits kept.</summary>
	Number = 3,

	/// <summary>A non-finite binary64 value.</summary>
	Float = 4,

	/// <summary>A sequence of Unicode scalar values.</summary>
	String = 5,

	/// <summary>A sequence of octets.</summary>
	Bytes = 6,

	/// <summary>A date, a time of day and a UTC offset.</summary>
	Timestamp = 7,

	/// <summary>A calendar date.</summary>
	Date = 8,

	/// <summary>A time of day without offset.</summary>
	Time = 9,

	/// <summary>A signed length of time.</summary>
	Duration = 10,

	/// <summary>A 128-bit identifier.</summary>
	Uuid = 11,

	/// <summary>An IPv4 or IPv6 address.</summary>
	IpAddress = 12,

	/// <summary>A URI reference.</summary>
	Uri = 13,

	/// <summary>Ordered values.</summary>
	List = 14,

	/// <summary>Ordered entries with unique keys.</summary>
	Map = 15,

	/// <summary>A tag name and at most one payload.</summary>
	Tagged = 16,
}
