// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.AspNetCore;

/// <summary>A shape.</summary>
[LodePolymorphic]
[LodeDerivedType(
	typeof(Circle),
	"Circle")]
[LodeDerivedType(
	typeof(Rect),
	"Rect")]
public abstract record Shape;

/// <summary>A circle.</summary>
/// <param name="R">The radius.</param>
public sealed record Circle(double R) : Shape;

/// <summary>A rectangle.</summary>
/// <param name="W">The width.</param>
/// <param name="H">The height.</param>
public sealed record Rect(double W, double H) : Shape;

/// <summary>A drawing.</summary>
/// <param name="Name">The name.</param>
/// <param name="Shape">The shape.</param>
public sealed record Drawing(string Name, Shape Shape);

internal sealed record Numbers(List<int> A);

internal sealed record Number(int A);

[LodeSerializable(typeof(Drawing))]
[LodeSerializable(typeof(Numbers))]
[LodeSerializable(typeof(Number))]
internal sealed partial class SampleContext : LodeSerializerContext;
