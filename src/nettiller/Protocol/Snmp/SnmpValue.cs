// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Text;

namespace GoldBull.NetTiller.Protocol.Snmp;

/// <summary>The value of a variable: one of the kinds of <see cref="SnmpValueKind"/>. Values of one kind and content are equal.</summary>
public sealed record SnmpValue
{
	// What ToString shows of a value at most.
	private const int SHOWN = 64;

	private readonly byte[] _octets;

	/// <summary>Initializes an OCTET STRING value from text.</summary>
	/// <param name="text">The text, which travels as UTF-8. <see cref="Text"/> gives back what those octets read as.</param>
	/// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
	public SnmpValue(string text)
	{
		ArgumentNullException.ThrowIfNull(text);

		Kind = SnmpValueKind.OctetString;
		_octets = Encoding.UTF8.GetBytes(text);
	}

	private SnmpValue(SnmpValueKind kind, int signed = 0, ulong unsigned = 0, byte[]? octets = null, SnmpOid? oid = null, byte unknownTag = 0)
	{
		Kind = kind;
		SignedNumber = signed;
		UnsignedNumber = unsigned;
		_octets = octets ?? [];
		Oid = oid;
		UnknownTag = unknownTag;
	}

	/// <summary>Gets the NULL value.</summary>
	/// <value>The value.</value>
	public static SnmpValue Null { get; } = new(SnmpValueKind.Null);

	/// <summary>Gets the <c>noSuchObject</c> exception.</summary>
	/// <value>The value.</value>
	public static SnmpValue NoSuchObject { get; } = new(SnmpValueKind.NoSuchObject);

	/// <summary>Gets the <c>noSuchInstance</c> exception.</summary>
	/// <value>The value.</value>
	public static SnmpValue NoSuchInstance { get; } = new(SnmpValueKind.NoSuchInstance);

	/// <summary>Gets the <c>endOfMibView</c> exception.</summary>
	/// <value>The value.</value>
	public static SnmpValue EndOfMibView { get; } = new(SnmpValueKind.EndOfMibView);

	/// <summary>Gets the type of the value.</summary>
	/// <value><see cref="SnmpValueKind.OctetString"/> for a value created from text.</value>
	public SnmpValueKind Kind { get; }

	/// <summary>Gets the number of an INTEGER value.</summary>
	/// <value>0 for another kind.</value>
	public int SignedNumber { get; }

	/// <summary>Gets the number of a Counter32, Gauge32, TimeTicks or Counter64 value.</summary>
	/// <value>0 for another kind.</value>
	public ulong UnsignedNumber { get; }

	/// <summary>Gets the octets of an OCTET STRING, IpAddress, Opaque or unknown value.</summary>
	/// <value>Empty for another kind.</value>
	public ReadOnlyMemory<byte> Octets => _octets;

	/// <summary>Gets the identifier of an OBJECT IDENTIFIER value.</summary>
	/// <value><see langword="null"/> for another kind.</value>
	public SnmpOid? Oid { get; }

	/// <summary>Gets the identifier octet of a value of a type this package does not know.</summary>
	/// <value>0 for another kind.</value>
	public byte UnknownTag { get; }

	/// <summary>Gets the value as text.</summary>
	/// <value>
	/// An OCTET STRING read as UTF-8; a number in invariant digits; an object identifier or an IpAddress in dotted text; Opaque and unknown octets in hexadecimal; empty for NULL and the exceptions.
	/// </value>
	public string Text => Format(_octets.Length);

	/// <summary>Creates an INTEGER value.</summary>
	/// <param name="number">The number.</param>
	/// <returns>The value.</returns>
	public static SnmpValue Integer32(int number) => new(SnmpValueKind.Integer32, signed: number);

	/// <summary>Creates an OCTET STRING value from octets.</summary>
	/// <param name="octets">The octets, which are copied.</param>
	/// <returns>The value.</returns>
	public static SnmpValue OctetString(ReadOnlySpan<byte> octets) => new(SnmpValueKind.OctetString, octets: octets.ToArray());

	/// <summary>Creates an OBJECT IDENTIFIER value.</summary>
	/// <param name="oid">The identifier.</param>
	/// <returns>The value.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="oid"/> is <see langword="null"/>.</exception>
	public static SnmpValue ObjectIdentifier(SnmpOid oid)
	{
		ArgumentNullException.ThrowIfNull(oid);

		return new(SnmpValueKind.ObjectIdentifier, oid: oid);
	}

	/// <summary>Creates an IpAddress value.</summary>
	/// <param name="octets">The four octets, in network order.</param>
	/// <returns>The value.</returns>
	/// <exception cref="ArgumentException"><paramref name="octets"/> does not have four octets.</exception>
	public static SnmpValue IpAddress(ReadOnlySpan<byte> octets) =>
		octets.Length == 4 ? new(SnmpValueKind.IpAddress, octets: octets.ToArray()) : throw new ArgumentException("An IpAddress has four octets.", nameof(octets));

	/// <summary>Creates a Counter32 value.</summary>
	/// <param name="number">The count.</param>
	/// <returns>The value.</returns>
	public static SnmpValue Counter32(uint number) => new(SnmpValueKind.Counter32, unsigned: number);

	/// <summary>Creates a Gauge32 value.</summary>
	/// <param name="number">The gauge.</param>
	/// <returns>The value.</returns>
	public static SnmpValue Gauge32(uint number) => new(SnmpValueKind.Gauge32, unsigned: number);

	/// <summary>Creates a TimeTicks value.</summary>
	/// <param name="hundredths">The time in hundredths of a second.</param>
	/// <returns>The value.</returns>
	public static SnmpValue TimeTicks(uint hundredths) => new(SnmpValueKind.TimeTicks, unsigned: hundredths);

	/// <summary>Creates an Opaque value.</summary>
	/// <param name="octets">The octets, which are copied.</param>
	/// <returns>The value.</returns>
	public static SnmpValue Opaque(ReadOnlySpan<byte> octets) => new(SnmpValueKind.Opaque, octets: octets.ToArray());

	/// <summary>Creates a Counter64 value.</summary>
	/// <param name="number">The count.</param>
	/// <returns>The value.</returns>
	public static SnmpValue Counter64(ulong number) => new(SnmpValueKind.Counter64, unsigned: number);

	/// <summary>Formats the octets as hexadecimal text.</summary>
	/// <returns>The text, in lower case.</returns>
	public string ToHexString() => Convert.ToHexStringLower(_octets);

	/// <summary>Tells whether the values have the same kind and content.</summary>
	/// <param name="other">The value to compare with.</param>
	/// <returns><see langword="true"/> when they do.</returns>
	public bool Equals(SnmpValue? other) =>
		other is not null
		&& Kind == other.Kind
		&& SignedNumber == other.SignedNumber
		&& UnsignedNumber == other.UnsignedNumber
		&& UnknownTag == other.UnknownTag
		&& EqualityComparer<SnmpOid?>.Default.Equals(Oid, other.Oid)
		&& _octets.AsSpan().SequenceEqual(other._octets);

	/// <inheritdoc/>
	public override int GetHashCode()
	{
		HashCode hash = default;
		hash.Add(Kind);
		hash.Add(SignedNumber);
		hash.Add(UnsignedNumber);
		hash.Add(UnknownTag);
		hash.Add(Oid);
		hash.AddBytes(_octets);
		return hash.ToHashCode();
	}

	/// <summary>Names the kind and shows the start of the value, so that a long value does not fill a log.</summary>
	/// <returns>The kind and at most 64 characters of the value, with control characters replaced by dots.</returns>
	/// <remarks>A value comes from the agent and can be a secret, a community among them: it is not to be logged.</remarks>
	public override string ToString()
	{
		string text = Format(Math.Min(_octets.Length, SHOWN));
		string shown = string.Create(Math.Min(text.Length, SHOWN), text, static (characters, source) =>
		{
			for (int i = 0; i < characters.Length; i++)
			{
				char character = source[i];
				characters[i] = char.IsControl(character) || character is '\u2028' or '\u2029' ? '.' : character;
			}
		});
		return $"{Kind}: {shown}{(_octets.Length > SHOWN ? "..." : string.Empty)}";
	}

	// A value of a type this package does not know, which only a decoder makes.
	internal static SnmpValue Unknown(byte tag, ReadOnlySpan<byte> octets) => new(SnmpValueKind.Unknown, octets: octets.ToArray(), unknownTag: tag);

	// The text of the value, of which only the first octets are read.
	private string Format(int octets) => Kind switch
	{
		SnmpValueKind.OctetString => Encoding.UTF8.GetString(_octets, 0, octets),
		SnmpValueKind.Integer32 => SignedNumber.ToString(CultureInfo.InvariantCulture),
		SnmpValueKind.Counter32 or SnmpValueKind.Gauge32 or SnmpValueKind.TimeTicks or SnmpValueKind.Counter64 => UnsignedNumber.ToString(CultureInfo.InvariantCulture),
		SnmpValueKind.ObjectIdentifier => Oid!.Value, // this kind always has one
		SnmpValueKind.IpAddress => string.Join('.', _octets),
		SnmpValueKind.Opaque or SnmpValueKind.Unknown => Convert.ToHexStringLower(_octets, 0, octets),
		_ => string.Empty,
	};
}
