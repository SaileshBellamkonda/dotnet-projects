// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Json.Pointer.Internal;

namespace GoldBull.Json.Pointer;

/// <summary>
/// Tests a JSON Pointer against input that is built to be large or deep, and round trips generated pointers.
/// </summary>
/// <remarks>
/// <para>
/// The limit of 8,192 characters is a decision of this repository. A deep document is built and checked with loops only,
/// and is never handed to a method that walks it recursively.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PointerHostileTests
{
	private const int HUGE = 10_000_000;

	// Far less than any copy of the huge input would take.
	private const long SMALL_ALLOCATION = 100_000;

	[Fact]
	public void Parse_AtAndBeyondTheLimit_ShouldAcceptAndRefuse()
	{
		string longest = new('/', JsonPointer.MaxLength);

		Assert.Equal(JsonPointer.MaxLength, JsonPointer.Parse(longest).Segments.Count);
		Assert.Throws<JsonPointerException>(() => JsonPointer.Parse(longest + "/"));
	}

	// Each input is refused before it is copied, split, escaped or decoded.
	[Fact]
	public void Members_WithHugeInput_ShouldRefuseItWithoutCopyingIt()
	{
		string text = new('/', HUGE);
		string segment = new('~', HUGE);
		string fragment = "#" + new string('a', HUGE);

		// The first refusals pay for what is set up once.
		RefuseAll("/" + new string('a', JsonPointer.MaxLength), new string('~', JsonPointer.MaxLength), "#" + new string('a', 10 * JsonPointer.MaxLength));
		long before = GC.GetAllocatedBytesForCurrentThread();
		RefuseAll(text, segment, fragment);

		Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, SMALL_ALLOCATION);
	}

	[Fact]
	public void Create_WithAVeryLongSequence_ShouldStopAtTheLimit()
	{
		int taken = 0;

		IEnumerable<string> Segments()
		{
			while (taken < HUGE)
			{
				taken++;
				yield return "a";
			}
		}

		Assert.Throws<JsonPointerException>(() => JsonPointer.Create(Segments()));
		Assert.Equal((JsonPointer.MaxLength / 2) + 1, taken);
	}

	// 4,096 tokens of one character fill the limit: "/a" is two characters.
	[Fact]
	public void TryGetTrySetAndTryRemove_AtGreatDepth_ShouldWork()
	{
		const int DEPTH = 4_096;
		JsonNode document = JsonValue.Create(1);
		for (int level = 0; level < DEPTH; level++)
		{
			document = new JsonObject { ["a"] = document };
		}

		JsonPointer pointer = JsonPointer.Parse(string.Concat(Enumerable.Repeat("/a", DEPTH)));

		Assert.Equal(DEPTH, pointer.Segments.Count);
		Assert.True(pointer.TryGet(document, out JsonNode? value));
		Assert.Equal(1, value!.GetValue<int>());
		Assert.True(pointer.TrySet(document, JsonValue.Create(2)));
		Assert.Equal(2, pointer.Get(document)!.GetValue<int>());
		Assert.True(pointer.TryRemove(document));
		Assert.False(pointer.TryGet(document, out _));
		Assert.True(pointer.Parent!.TryGet(document, out _));
	}

	[Fact]
	public void TryGet_ThroughDeepArrays_ShouldWork()
	{
		const int DEPTH = 4_096;
		JsonNode document = JsonValue.Create(1);
		for (int level = 0; level < DEPTH; level++)
		{
			document = new JsonArray(document);
		}

		Assert.True(JsonPointer.Parse(string.Concat(Enumerable.Repeat("/0", DEPTH))).TryGet(document, out JsonNode? value));
		Assert.Equal(1, value!.GetValue<int>());
	}

	// A value that has a parent is copied. System.Text.Json's own copy is recursive, as is reading the options of a deep
	// node, so both overflow the stack at this depth.
	[Fact]
	public void TrySetAndTryInsert_WithAVeryDeepParentedValue_ShouldCopyIt()
	{
		const int DEPTH = 100_000;
		JsonNode deep = JsonValue.Create(1);
		for (int level = 0; level < DEPTH; level++)
		{
			deep = level % 2 == 0 ? new JsonObject { ["a"] = deep } : new JsonArray(deep);
		}

		JsonObject holder = new() { ["value"] = deep };
		JsonNode inner = deep;
		for (int level = 0; level < DEPTH - 10; level++)
		{
			inner = Child(inner)!;
		}

		JsonObject document = [];
		JsonArray list = [];

		Assert.True(JsonPointer.Parse("/whole").TrySet(document, deep));
		Assert.True(JsonPointer.Parse("/inner").TrySet(document, inner));
		Assert.True(PointerResolver.TryInsert(list, JsonPointer.Parse("/0"), deep));

		Assert.True(ReferenceEquals(holder, deep.Parent));
		AssertCopy(deep, document["whole"], DEPTH);
		AssertCopy(inner, document["inner"], 10);
		AssertCopy(deep, list[0], DEPTH);
	}

	// The seed is fixed, so a failure happens again.
	[Fact]
	[SuppressMessage("Security", "CA5394:Do not use insecure randomness", Justification = "A repeatable sequence of test input, not a secret.")]
	public void RandomPointers_ShouldRoundTripThroughBothForms()
	{
		string[] characters = ["a", "~", "/", "0", "1", " ", "\U0001F600"];
		Random random = new(6901);

		for (int number = 0; number < 500; number++)
		{
			string[] segments = new string[random.Next(7)];
			for (int position = 0; position < segments.Length; position++)
			{
				segments[position] = string.Concat(Enumerable.Range(0, random.Next(9)).Select(_ => characters[random.Next(characters.Length)]));
			}

			JsonPointer pointer = JsonPointer.Create(segments);
			JsonPointer parsed = JsonPointer.Parse(pointer.ToString());
			JsonPointer decoded = JsonPointer.ParseUriFragment(pointer.ToUriFragment());

			Assert.Equal(segments, parsed.Segments);
			Assert.Equal(segments, decoded.Segments);
			Assert.Equal(pointer, parsed);
			Assert.Equal(pointer, decoded);
			Assert.DoesNotContain(' ', pointer.ToUriFragment());
			Assert.True(Ascii.IsValid(pointer.ToUriFragment()));
		}
	}

	private static JsonNode? Child(JsonNode node)
		=> node is JsonObject members ? members["a"] : ((JsonArray)node)[0];

	// Walks both trees side by side. No assertion is given a node, because a failure message would walk it recursively.
	private static void AssertCopy(JsonNode source, JsonNode? copy, int depth)
	{
		int levels = 0;
		while (source is JsonObject or JsonArray)
		{
			Assert.False(ReferenceEquals(source, copy));
			Assert.True(source is JsonObject ? copy is JsonObject : copy is JsonArray);
			source = Child(source)!;
			copy = Child(copy!);
			levels++;
		}

		Assert.Equal(depth, levels);
		Assert.False(ReferenceEquals(source, copy));
		Assert.Equal(1, copy!.GetValue<int>());
	}

	private static void RefuseAll(string text, string segment, string fragment)
	{
		Assert.False(JsonPointer.TryParse(text, out _, out _));
		Assert.Throws<JsonPointerException>(() => JsonPointer.Create([segment]));
		Assert.Throws<JsonPointerException>(() => JsonPointer.Root.Append(segment));
		Assert.Throws<JsonPointerException>(() => JsonPointer.ParseUriFragment(fragment));
	}
}
