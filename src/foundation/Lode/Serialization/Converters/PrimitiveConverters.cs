// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Immutable;
using System.Net;
using System.Numerics;

using GoldBull.Lode.Model;

namespace GoldBull.Lode.Serialization.Converters;

/// <summary>
/// The metadata of the types that map to one kind of value.
/// </summary>
/// <remarks>
/// <para>
/// Supports the code that the source generator emits. It is not for direct use.
/// </para>
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Never)]
[SuppressMessage(
	"Naming",
	"CA1720:Identifiers should not contain type names",
	Justification = "Each property is named after the type it converts.")]
public static class PrimitiveConverters
{
	/// <summary>Gets the metadata of <see cref="bool"/>.</summary>
	/// <value>Reads and writes a Boolean.</value>
	public static LodeTypeInfo<bool> Boolean { get; } = Scalar<bool, LodeBoolean>(n => n.Value, v => new LodeBoolean(v));

	/// <summary>Gets the metadata of <see cref="sbyte"/>.</summary>
	/// <value>Reads an Integer in the range of the type.</value>
	public static LodeTypeInfo<sbyte> SByte { get; } = Integer<sbyte>();

	/// <summary>Gets the metadata of <see cref="byte"/>.</summary>
	/// <value>Reads an Integer in the range of the type.</value>
	public static LodeTypeInfo<byte> Byte { get; } = Integer<byte>();

	/// <summary>Gets the metadata of <see cref="short"/>.</summary>
	/// <value>Reads an Integer in the range of the type.</value>
	public static LodeTypeInfo<short> Int16 { get; } = Integer<short>();

	/// <summary>Gets the metadata of <see cref="ushort"/>.</summary>
	/// <value>Reads an Integer in the range of the type.</value>
	public static LodeTypeInfo<ushort> UInt16 { get; } = Integer<ushort>();

	/// <summary>Gets the metadata of <see cref="int"/>.</summary>
	/// <value>Reads an Integer in the range of the type.</value>
	public static LodeTypeInfo<int> Int32 { get; } = Integer<int>();

	/// <summary>Gets the metadata of <see cref="uint"/>.</summary>
	/// <value>Reads an Integer in the range of the type.</value>
	public static LodeTypeInfo<uint> UInt32 { get; } = Integer<uint>();

	/// <summary>Gets the metadata of <see cref="long"/>.</summary>
	/// <value>Reads an Integer in the range of the type.</value>
	public static LodeTypeInfo<long> Int64 { get; } = Integer<long>();

	/// <summary>Gets the metadata of <see cref="ulong"/>.</summary>
	/// <value>Reads an Integer in the range of the type.</value>
	public static LodeTypeInfo<ulong> UInt64 { get; } = Integer<ulong>();

	/// <summary>Gets the metadata of <see cref="Int128"/>.</summary>
	/// <value>Reads an Integer in the range of the type.</value>
	public static LodeTypeInfo<Int128> Int128 { get; } = Integer<Int128>();

	/// <summary>Gets the metadata of <see cref="UInt128"/>.</summary>
	/// <value>Reads an Integer in the range of the type.</value>
	public static LodeTypeInfo<UInt128> UInt128 { get; } = Integer<UInt128>();

	/// <summary>Gets the metadata of <see cref="BigInteger"/>.</summary>
	/// <value>Reads and writes an Integer of any size.</value>
	public static LodeTypeInfo<BigInteger> BigInteger { get; } = Scalar<BigInteger, LodeInteger>(n => n.Value, v => new LodeInteger(v));

	/// <summary>Gets the metadata of <see cref="decimal"/>.</summary>
	/// <value>Reads a Number or an Integer that it holds exactly.</value>
	public static LodeTypeInfo<decimal> Decimal { get; } = new ScalarTypeInfo<decimal>(NumberConversions.TryReadDecimal, NumberConversions.Write);

	/// <summary>Gets the metadata of <see cref="double"/>.</summary>
	/// <value>Reads a Number, a Float or an Integer that it holds exactly.</value>
	public static LodeTypeInfo<double> Double { get; } = new ScalarTypeInfo<double>(NumberConversions.TryReadDouble, NumberConversions.Write);

	/// <summary>Gets the metadata of <see cref="float"/>.</summary>
	/// <value>Reads a Number, a Float or an Integer that it holds exactly.</value>
	public static LodeTypeInfo<float> Single { get; } = new ScalarTypeInfo<float>(NumberConversions.TryReadSingle, NumberConversions.Write);

	/// <summary>Gets the metadata of <see cref="string"/>.</summary>
	/// <value>Reads and writes a String.</value>
	public static LodeTypeInfo<string> String { get; } = Scalar<string, LodeString>(n => n.Value, v => new LodeString(v));

	/// <summary>Gets the metadata of <see cref="char"/>.</summary>
	/// <value>Reads a String of one UTF-16 code unit.</value>
	public static LodeTypeInfo<char> Char { get; } = new ScalarTypeInfo<char>(
		(LodeNode node, out char value) =>
		{
			bool fits = node is LodeString { Value.Length: 1 };
			value = fits ? ((LodeString)node).Value[0] : default;
			return fits;
		},
		v => new LodeString(new string(v, 1)));

	/// <summary>Gets the metadata of <see cref="DateTime"/>.</summary>
	/// <value>Reads a Timestamp as a value of kind <see cref="DateTimeKind.Utc"/>.</value>
	public static LodeTypeInfo<DateTime> DateTime { get; } = Scalar<DateTime, LodeTimestamp>(n => n.Value.UtcDateTime, WriteDateTime);

	/// <summary>Gets the metadata of <c>byte[]</c>.</summary>
	/// <value>Reads and writes Bytes.</value>
	public static LodeTypeInfo<byte[]> Bytes { get; } = Scalar<byte[], LodeBytes>(n => n.Value.ToArray(), v => new LodeBytes(v));

	/// <summary>Gets the metadata of <see cref="DateTimeOffset"/>.</summary>
	/// <value>Reads and writes a Timestamp.</value>
	public static LodeTypeInfo<DateTimeOffset> DateTimeOffset { get; } = Scalar<DateTimeOffset, LodeTimestamp>(n => n.Value, v => new LodeTimestamp(v));

	/// <summary>Gets the metadata of <see cref="DateOnly"/>.</summary>
	/// <value>Reads and writes a Date.</value>
	public static LodeTypeInfo<DateOnly> DateOnly { get; } = Scalar<DateOnly, LodeDate>(n => n.Value, v => new LodeDate(v));

	/// <summary>Gets the metadata of <see cref="TimeOnly"/>.</summary>
	/// <value>Reads and writes a Time.</value>
	public static LodeTypeInfo<TimeOnly> TimeOnly { get; } = Scalar<TimeOnly, LodeTime>(n => n.Value, v => new LodeTime(v));

	/// <summary>Gets the metadata of <see cref="TimeSpan"/>.</summary>
	/// <value>Reads and writes a Duration.</value>
	public static LodeTypeInfo<TimeSpan> TimeSpan { get; } = Scalar<TimeSpan, LodeDuration>(n => n.Value, v => new LodeDuration(v));

	/// <summary>Gets the metadata of <see cref="Guid"/>.</summary>
	/// <value>Reads and writes a Uuid.</value>
	public static LodeTypeInfo<Guid> Guid { get; } = Scalar<Guid, LodeUuid>(n => n.Value, v => new LodeUuid(v));

	/// <summary>Gets the metadata of <see cref="IPAddress"/>.</summary>
	/// <value>Reads and writes an IpAddress.</value>
	public static LodeTypeInfo<IPAddress> IPAddress { get; } = Scalar<IPAddress, LodeIpAddress>(n => n.Value, v => new LodeIpAddress(StringForms.Unscoped(v)));

	/// <summary>Gets the metadata of <see cref="Uri"/>.</summary>
	/// <value>Reads and writes a Uri, keeping its text.</value>
	public static LodeTypeInfo<Uri> Uri { get; } = new ScalarTypeInfo<Uri>(TryReadUri, WriteUri);

	/// <summary>Gets the metadata of <c>Memory&lt;byte&gt;</c>.</summary>
	/// <value>Reads and writes Bytes.</value>
	public static LodeTypeInfo<Memory<byte>> MemoryBytes { get; } = Scalar<Memory<byte>, LodeBytes>(n => n.Value.ToArray(), v => new LodeBytes(v.Span));

	/// <summary>Gets the metadata of <c>ReadOnlyMemory&lt;byte&gt;</c>.</summary>
	/// <value>Reads and writes Bytes.</value>
	public static LodeTypeInfo<ReadOnlyMemory<byte>> ReadOnlyMemoryBytes { get; } = Scalar<ReadOnlyMemory<byte>, LodeBytes>(n => n.Value.ToArray(), v => new LodeBytes(v.Span));

	/// <summary>Gets the metadata of <c>ImmutableArray&lt;byte&gt;</c>.</summary>
	/// <value>Reads and writes Bytes.</value>
	public static LodeTypeInfo<ImmutableArray<byte>> ImmutableBytes { get; } = Scalar<ImmutableArray<byte>, LodeBytes>(n => ImmutableArray.Create(n.Value.Span), WriteImmutableBytes);

	/// <summary>Gets the metadata of <c>Version</c>.</summary>
	/// <value>Reads two to four numbers joined by dots.</value>
	public static LodeTypeInfo<System.Version> Version { get; } = Text<System.Version>(StringForms.TryReadVersion, v => v.ToString());

	/// <summary>Gets the metadata of <c>IPEndPoint</c>.</summary>
	/// <value>Reads an address with its port.</value>
	public static LodeTypeInfo<System.Net.IPEndPoint> IPEndPoint { get; } = Text<System.Net.IPEndPoint>(StringForms.TryReadEndPoint, v => { StringForms.Unscoped(v.Address); return v.ToString(); });

	/// <summary>Gets the metadata of <c>IPNetwork</c>.</summary>
	/// <value>Reads an address with its prefix length.</value>
	public static LodeTypeInfo<System.Net.IPNetwork> IPNetwork { get; } = Text<System.Net.IPNetwork>(StringForms.TryReadNetwork, v => { StringForms.Unscoped(v.BaseAddress); return v.ToString(); });

	/// <summary>Gets the metadata of <c>Regex</c>.</summary>
	/// <value>Reads a pattern, or a map of a pattern and options, within the pattern limits.</value>
	public static LodeTypeInfo<System.Text.RegularExpressions.Regex> Regex { get; } = new RegexTypeInfo();

	/// <summary>Gets the metadata of <see cref="LodeNode"/>.</summary>
	/// <value>Keeps any value as it is, tags included.</value>
	public static LodeTypeInfo<LodeNode> Node { get; } = new NodeTypeInfo();

	private static ScalarTypeInfo<T> Scalar<T, TNode>(Func<TNode, T> read, Func<T, LodeNode> write)
		where TNode : LodeNode
		=> new(
			(LodeNode node, [MaybeNullWhen(false)] out T value) =>
			{
				bool matches = node is TNode;
				value = matches ? read((TNode)node) : default;
				return matches;
			},
			write);

	private static ScalarTypeInfo<T> Text<T>(ScalarReader<string, T> read, Func<T, string> write)
		=> new(
			(LodeNode node, [MaybeNullWhen(false)] out T value) =>
			{
				value = default;
				return node is LodeString text && read(text.Value, out value);
			},
			v => new LodeString(write(v)));

	private static LodeBytes WriteImmutableBytes(ImmutableArray<byte> value)
		=> value.IsDefault
			? throw new InvalidOperationException("The ImmutableArray is not initialized.")
			: new LodeBytes(value.AsSpan());

	private static ScalarTypeInfo<T> Integer<T>()
		where T : IBinaryInteger<T>, IMinMaxValue<T>
		=> new(
			(LodeNode node, [MaybeNullWhen(false)] out T value) =>
			{
				bool fits = node is LodeInteger integer
					&& integer.Value >= System.Numerics.BigInteger.CreateChecked(T.MinValue)
					&& integer.Value <= System.Numerics.BigInteger.CreateChecked(T.MaxValue);
				value = fits ? T.CreateChecked(((LodeInteger)node).Value) : default;
				return fits;
			},
			v => new LodeInteger(System.Numerics.BigInteger.CreateChecked(v)));

	// Nothing says which instant an Unspecified value means.
	private static LodeTimestamp WriteDateTime(DateTime value)
		=> value.Kind == DateTimeKind.Unspecified
			? throw new InvalidOperationException("A DateTime of kind Unspecified names no instant.")
			: new LodeTimestamp(new DateTimeOffset(value.ToUniversalTime(), System.TimeSpan.Zero));

	private static bool TryReadUri(LodeNode node, [MaybeNullWhen(false)] out Uri value)
	{
		value = null;
		return node is LodeUri uri && System.Uri.TryCreate(uri.Text, UriKind.RelativeOrAbsolute, out value);
	}

	private static LodeUri WriteUri(Uri value)
		=> StandardTags.IsUriReference(value.OriginalString)
			? new LodeUri(value.OriginalString)
			: throw new InvalidOperationException("The text of the Uri is no URI reference.");
}
