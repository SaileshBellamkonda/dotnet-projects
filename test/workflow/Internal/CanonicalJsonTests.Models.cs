// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

namespace GoldBull.Workflow.Internal;

public sealed partial class CanonicalJsonTests
{
	private sealed class FieldsOnly
	{
		public int Size;

		public string? Label;
	}

	private record Plain(int A);

	private sealed record Extended(int A, int Extra) : Plain(A);

	private sealed record Alias(int A) : Plain(A);

	private sealed record Flat(int Size) : IShape;

	private sealed class Node
	{
		public Node? Other { get; set; }

		public Node? Another { get; set; }
	}

	private sealed class Holder
	{
		public Plain? Item { get; init; }
	}

	private sealed class FieldHolder
	{
		public Plain? Item;
	}

	private sealed class ExactHolder
	{
		public Extended? Item { get; init; }
	}

	private sealed class ObjectHolder
	{
		public object? Value { get; init; }
	}

	private sealed record Sealed(int Extra);

	private sealed class Collections
	{
		public IReadOnlyList<Sealed>? A { get; init; }

		public IEnumerable<Sealed>? B { get; init; }
	}

	private sealed class Dictionaries
	{
		public IReadOnlyDictionary<string, Sealed>? C { get; init; }

		public IDictionary<string, Sealed>? D { get; init; }
	}

	private interface IShape
	{
		int Size { get; }
	}

	private sealed record Square(int Size, int Extra) : IShape;

	[JsonPolymorphic]
	[JsonDerivedType(typeof(Circle), "circle")]
	private abstract record Shape;

	private sealed record Circle(int Radius) : Shape;

	[JsonPolymorphic]
	[JsonDerivedType(typeof(ListedShape), "listed")]
	private record ListedShape;

	private sealed record UnlistedShape : ListedShape;

	[JsonPolymorphic(UnknownDerivedTypeHandling = JsonUnknownDerivedTypeHandling.FallBackToBaseType)]
	[JsonDerivedType(typeof(Listed), "listed")]
	private record Fallback(int A);

	private sealed record Listed(int A) : Fallback(A);

	private sealed record Unlisted(int A, int Extra) : Fallback(A);

	private sealed class PolymorphicHolder
	{
		public Shape? Shape { get; init; }
	}

	private abstract record TaggedInput
	{
		public string? Tag { get; init; }
	}

	private sealed record OrderLike : TaggedInput
	{
		public IReadOnlyList<LineLike> Lines { get; init; } = [];
	}

	private sealed record LineLike(string Sku, int Quantity);

	private sealed class Counted
	{
		private int _reads;

		public int Reads => ++_reads;
	}

	private sealed class Colliding
	{
		public int MarkerName { get; init; }

		[JsonPropertyName("markerName")]
		public int Other { get; init; }
	}

	private sealed class Failing(Exception failure)
	{
		[SuppressMessage("Design", "CA1065:Do not raise exceptions in unexpected locations", Justification = "The getter that fails is what the test is about.")]
		public string Value => throw failure;
	}

	private sealed class Normalizing : IJsonOnSerializing
	{
		public string? Name { get; set; }

		public void OnSerializing() => Name = Name?.ToUpperInvariant();
	}
}
