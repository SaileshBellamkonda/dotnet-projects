// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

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

internal sealed record Drawing(string Name, Shape Shape);

[LodeSerializable(typeof(Drawing))]
internal sealed partial class DrawingContext : LodeSerializerContext;
