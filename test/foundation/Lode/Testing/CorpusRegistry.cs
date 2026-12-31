// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Serialization;
using GoldBull.Lode.Serialization.Converters;

namespace GoldBull.Lode.Testing;

/// <summary>
/// The program type of the vectors that have a registry: a base type with two records and no default.
/// </summary>
internal sealed class CorpusRegistry : LodeSerializerContext
{
	private readonly LodeTypeInfo<Shape> _shape = LodeMetadata.CreatePolymorphic<Shape>(
		[
			new("Circle", () => LodeMetadata.CreateObject<Circle>(
				[new("r", () => PrimitiveConverters.Double, c => c.R)],
				v => new Circle(v.Get<double>(0)),
				baseTags: new LodeTag("Circle"))),
			new("Rect", () => LodeMetadata.CreateObject<Rect>(
				[new("w", () => PrimitiveConverters.Double, r => r.W), new("h", () => PrimitiveConverters.Double, r => r.H)],
				v => new Rect(v.Get<double>(0), v.Get<double>(1)),
				baseTags: new LodeTag("Rect"))),
		],
		static tag => tag.SequenceEqual("Circle"u8) ? 0 : tag.SequenceEqual("Rect"u8) ? 1 : -1);

	/// <inheritdoc/>
	public override LodeTypeInfo? GetTypeInfo(Type type)
		=> type == typeof(Shape) ? _shape : null;
}
