// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Net;
using System.Text.RegularExpressions;

namespace GoldBull.Lode;

[LodePolymorphic]
[LodeDerivedType(
	typeof(Circle),
	"Circle",
	ReadAliases = ["Disc"])]
[LodeDerivedType(typeof(Rect), "Rect")]
[LodeDefaultType(typeof(Circle))]
internal abstract record Shape;

internal sealed record Circle(double R) : Shape;

internal sealed record Rect(double W, double H) : Shape;

internal enum Finish
{
	Gloss,
	Matte,
}

internal sealed record Drawing(string Name, Shape Shape, Finish Finish, char Mark, DateTime Drawn, HashSet<int> Layers);

[Flags]
internal enum Layout
{
	None = 0,
	Left = 1,
	Top = 2,
}

internal sealed record Catalog(
	Layout Layout,
	SortedSet<string> Names,
	FrozenSet<int> Frozen,
	ImmutableArray<int> Array,
	Stack<int> Stack,
	ImmutableQueue<int> Queue,
	ImmutableSortedDictionary<int, string> Sorted,
	FrozenDictionary<Finish, int> Finishes,
	ReadOnlyMemory<byte> Data,
	(int, string) Pair,
	Tuple<int, int, int, int, int, int, int, Tuple<int>> Long,
	KeyValuePair<string, char> Entry,
	Version Version,
	IPEndPoint EndPoint,
	IPNetwork Network,
	Regex Pattern);

[LodeSerializable(typeof(Catalog))]
[LodeSerializable(typeof(Drawing))]
internal sealed partial class DrawingContext : LodeSerializerContext;
