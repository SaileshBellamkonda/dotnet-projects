// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Generators;

/// <summary>
/// The sources that the generator tests compile.
/// </summary>
internal static class Samples
{
	public const string SHAPES = """
		namespace Contoso.Shapes
		{
			[LodePolymorphic]
			[LodeDerivedType(typeof(Circle), "Circle", ReadAliases = new[] { "Disc" })]
			[LodeDerivedType(typeof(Rect), "Rect")]
			[LodeDefaultType(typeof(Circle))]
			public abstract record Shape;

			public sealed record Circle(double R) : Shape;

			public sealed record Rect(double W, double H) : Shape;

			public sealed record Drawing(string Name, Shape Shape);

			[LodeSerializable(typeof(Drawing))]
			public sealed partial class DrawingContext : LodeSerializerContext;
		}

		public static class Probe
		{
			public static string Run()
			{
				var context = new Contoso.Shapes.DrawingContext();
				var read = LodeSerializer.Deserialize<Contoso.Shapes.Drawing>("name: \"wheel\"\nshape: @Disc({ r: 2.5 })"u8, context);
				return read.Value + "|" + Encoding.UTF8.GetString(LodeSerializer.Serialize(read.Value!, context)).Replace("\r", "").Replace("\n", " ");
			}
		}
		""";

	public const string ORDERED = """
		namespace Contoso
		{
			[LodePolymorphic]
			[LodeDerivedType(typeof(Z), "zeta", ReadAliases = new[] { "y", "b" })]
			[LodeDerivedType(typeof(Off), "Off")]
			[LodeDefaultType(typeof(Z))]
			public abstract record Second;

			public sealed record Z(int V) : Second;

			public sealed record Off : Second;

			[LodePolymorphic]
			[LodeDerivedType(typeof(Id), "Id", IsNewtype = true)]
			public abstract record First;

			public sealed record Id(string Value) : First;
		}
		""";
}
