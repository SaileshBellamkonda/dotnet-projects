// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Http;

[LodePolymorphic]
[LodeDerivedType(
	typeof(Circle),
	"Circle")]
internal abstract record Shape;

internal sealed record Circle(double R) : Shape;

internal sealed record Drawing(string Name, Shape Shape);

internal sealed record Number(int V);

[LodeSerializable(typeof(Drawing))]
[LodeSerializable(typeof(Number))]
internal sealed partial class SampleContext : LodeSerializerContext;
