// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Sample.Polymorphism;

/// <summary>
/// A shape. The attributes form a closed registry: a document can select only the types listed here.
/// </summary>
[LodePolymorphic]
[LodeDerivedType(typeof(Circle), "Circle")]
[LodeDerivedType(typeof(Rectangle), "Rect", ReadAliases = ["Box"])]
[LodeDerivedType(typeof(Square), "Square", IsNewtype = true)]
[LodeDerivedType(typeof(Nothing), "Nothing")]
[LodeDefaultType(typeof(Circle))]
internal abstract record Shape;

/// <summary>A circle: a tag with a map payload, and the default type of an untagged value.</summary>
/// <param name="R">The radius.</param>
internal sealed record Circle(double R) : Shape;

/// <summary>A rectangle, which old documents call <c>@Box</c>.</summary>
/// <param name="W">The width.</param>
/// <param name="H">The height.</param>
internal sealed record Rectangle(double W, double H) : Shape;

/// <summary>A square: a newtype, so the payload is the value of its one member.</summary>
/// <param name="Side">The length of a side.</param>
internal sealed record Square(double Side) : Shape;

/// <summary>A unit variant: a tag without a payload.</summary>
internal sealed record Nothing : Shape;

/// <summary>The document.</summary>
/// <param name="Title">The title of the plan.</param>
/// <param name="Shapes">The shapes of the plan.</param>
internal sealed record FloorPlan(string Title, IReadOnlyList<Shape> Shapes);

/// <summary>The generated serializer metadata of <see cref="FloorPlan"/>.</summary>
[LodeSerializable(typeof(FloorPlan))]
internal sealed partial class PlanContext : LodeSerializerContext;
