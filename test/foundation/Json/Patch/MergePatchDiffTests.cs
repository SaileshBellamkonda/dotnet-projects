// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Json.Patch;

namespace GoldBull.Json.Tests.Patch;

/// <summary>
/// Computing a merge patch. The expectations follow from RFC 7396 section 2: a <c>null</c> member of a patch removes,
/// an object member is merged and every other value, an array with all it holds included, is taken as it is.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Security", "CA5394:Do not use insecure randomness", Justification = "A seeded sequence, so that a failure reproduces.")]
public sealed class MergePatchDiffTests
{
	[Theory]
	[InlineData("""{"a":1,"b":[2],"c":{"d":null}}""", """{"c":{"d":null},"b":[2],"a":1}""", "{}")]
	[InlineData("""{"a":1}""", """{"a":1.0}""", "{}")]
	[InlineData("""{"a":1,"b":2}""", """{"b":2}""", """{"a":null}""")]
	[InlineData("""{"a":null}""", "{}", """{"a":null}""")]
	[InlineData("""{"a":{"b":{"c":1,"d":2},"e":3}}""", """{"a":{"b":{"c":4,"d":2},"e":3}}""", """{"a":{"b":{"c":4}}}""")]
	[InlineData("""{"a":[1,2,3]}""", """{"a":[1,9,3]}""", """{"a":[1,9,3]}""")]
	[InlineData("""{"a":1}""", """{"a":{"b":2}}""", """{"a":{"b":2}}""")]
	[InlineData("""{"a":null}""", """{"a":{}}""", """{"a":{}}""")]
	[InlineData("""{}""", """{"a":[{"b":null}]}""", """{"a":[{"b":null}]}""")]
	[InlineData("""[1]""", """[{"b":null}]""", """[{"b":null}]""")]
	[InlineData("5", """{"a":1}""", """{"a":1}""")]
	[InlineData("5", "{}", "{}")]
	[InlineData("""{"a":1}""", "null", "null")]
	[InlineData("[1,2]", "[1,2]", "[1,2]")]
	[InlineData("7", "7", "7")]
	public void CreateDiff_ShouldGiveThePatch(string source, string target, string patch)
	{
		JsonNode? before = JsonNode.Parse(source);
		JsonNode? after = JsonNode.Parse(target);

		JsonMergePatch difference = JsonMergePatch.CreateDiff(before, after);

		Assert.Equal(patch, Text(difference.ToJsonNode()));
		Assert.True(JsonNode.DeepEquals(after, difference.Apply(before)));
		Assert.Equal(Text(JsonNode.Parse(source)), Text(before));
		Assert.Equal(Text(JsonNode.Parse(target)), Text(after));
	}

	// The target needs a member that is null, which a patch can only say as "remove it".
	[Theory]
	[InlineData("{}", """{"a":null}""")]
	[InlineData("""{"a":1}""", """{"a":null}""")]
	[InlineData("""{"a":{"b":1}}""", """{"a":{"b":null}}""")]
	[InlineData("{}", """{"a":{"b":{"c":null}}}""")]
	[InlineData("""{"a":[1]}""", """{"a":{"b":null}}""")]
	[InlineData("5", """{"a":null}""")]
	public void CreateDiff_WithANullThatCannotBeExpressed_ShouldFail(string source, string target)
	{
		JsonNode? before = JsonNode.Parse(source);
		JsonNode? after = JsonNode.Parse(target);

		Assert.False(JsonMergePatch.TryCreateDiff(before, after, out JsonMergePatch? difference, out JsonPatchException? error));
		Assert.Null(difference);
		Assert.Equal(-1, error.OperationIndex);
		Assert.Throws<JsonPatchException>(() => JsonMergePatch.CreateDiff(before, after));
	}

	// Names match code point by code point, also on an object that ignores case.
	[Fact]
	public void CreateDiff_WithCaseInsensitiveObjects_ShouldRenameByCase()
	{
		JsonNodeOptions options = new() { PropertyNameCaseInsensitive = true };
		JsonNode source = JsonNode.Parse("""{"A":1}""", options)!;

		JsonMergePatch difference = JsonMergePatch.CreateDiff(source, JsonNode.Parse("""{"a":1}""", options));

		Assert.Equal("""{"A":null,"a":1}""", Text(difference.ToJsonNode()));
		Assert.Equal("""{"a":1}""", Text(difference.Apply(source)));
	}

	// An object that ignores case cannot hold both casings. A new object in the result takes the options of the one it is put
	// in, unlike with JSON Patch, so it cannot hold them either.
	[Theory]
	[InlineData("""{"a":1}""", """{"a":1,"A":2}""")]
	[InlineData("{}", """{"a":1,"A":2}""")]
	[InlineData("""{"x":{"a":1}}""", """{"x":{"a":1,"A":2}}""")]
	[InlineData("{}", """{"x":{"a":1,"A":2}}""")]
	[InlineData("""{"x":5}""", """{"x":{"y":{"a":1,"A":2}}}""")]
	[InlineData("5", """{"a":1,"A":2}""")]
	public void CreateDiff_AddingASecondCasingToACaseInsensitiveObject_ShouldFail(string source, string target)
	{
		JsonNode before = JsonNode.Parse(source, new JsonNodeOptions { PropertyNameCaseInsensitive = true })!;

		Assert.False(JsonMergePatch.TryCreateDiff(before, JsonNode.Parse(target), out _, out _));
	}

	[Fact]
	public void CreateDiff_ShouldKeepNothingOfTheTarget()
	{
		JsonNode target = JsonNode.Parse("""{"a":[1]}""")!;

		JsonMergePatch difference = JsonMergePatch.CreateDiff(new JsonObject(), target);
		target["a"]!.AsArray().Add(2);

		Assert.Equal("""{"a":[1]}""", Text(difference.ToJsonNode()));
	}

	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	public void CreateDiff_BeyondALimit_ShouldFail(int limit)
	{
		JsonNode source = JsonNode.Parse("""{"a":{"b":1}}""")!;
		JsonPatchOptions options = limit == 0 ? new() { MaxWork = 3 } : new() { MaxDocumentDepth = 1 };

		Assert.False(JsonMergePatch.TryCreateDiff(source, source, out _, out _, options));
		Assert.Throws<JsonPatchException>(() => JsonMergePatch.CreateDiff(source, source, options));
	}

	[Fact]
	public void CreateDiff_WithARepeatedName_ShouldFail()
		=> Assert.Throws<JsonPatchException>(() => JsonMergePatch.CreateDiff(new JsonObject(), JsonNode.Parse("""{"a":{"b":1,"b":2}}""")));

	// The seed is fixed, so a failing pair can be produced again.
	[Fact]
	public void CreateDiff_WithRandomDocuments_ShouldExpressExactlyWhatAMergePatchCan()
	{
		Random random = new(7396);
		int expressed = 0;
		for (int round = 0; round < 300; round++)
		{
			JsonNode? source = Generate(random, 0);
			JsonNode? target = random.Next(2) == 0 ? Generate(random, 0) : Change(random, source);
			string pair = $"round {round}: {Text(source)} to {Text(target)}";

			bool done = JsonMergePatch.TryCreateDiff(source, target, out JsonMergePatch? difference, out _);

			Assert.True(done == Expressible(source, target), pair);
			if (done)
			{
				expressed++;
				Assert.True(JsonNode.DeepEquals(target, difference!.Apply(source)), $"{pair} by {Text(difference.ToJsonNode())}");
			}
		}

		Assert.InRange(expressed, 50, 250);
	}

	// A null member of the target must already be there; object members are looked into, nothing else is.
	private static bool Expressible(JsonNode? source, JsonNode? target)
	{
		if (target is not JsonObject members)
		{
			return true;
		}

		JsonObject? before = source as JsonObject;
		return members.All(member =>
		{
			JsonNode? old = null;
			bool there = before is not null && before.TryGetPropertyValue(member.Key, out old);
			return member.Value is null ? there && old is null : Expressible(old, member.Value);
		});
	}

	private static JsonNode? Generate(Random random, int depth)
	{
		// The documents themselves are objects: only the members of an object can be refused.
		switch (depth == 0 ? 5 : random.Next(depth < 3 ? 6 : 4))
		{
			case 0:
				return null;
			case 1:
			case 2:
				return JsonValue.Create(random.Next(3));
			case 3:
				return JsonValue.Create("x");
			case 4:
				JsonArray items = [];
				for (int count = random.Next(3); count > 0; count--)
				{
					items.Add(Generate(random, depth + 1));
				}

				return items;
			default:
				JsonObject members = [];
				foreach (string name in (string[])["a", "b", "c"])
				{
					if (random.Next(2) == 0)
					{
						members.Add(name, Generate(random, depth + 1));
					}
				}

				return members;
		}
	}

	// A target that shares most of the source, so that merging below the top is exercised.
	private static JsonNode? Change(Random random, JsonNode? source)
	{
		if (source is not JsonObject members)
		{
			return source?.DeepClone();
		}

		JsonObject changed = [];
		foreach (KeyValuePair<string, JsonNode?> member in members)
		{
			switch (random.Next(5))
			{
				case 0:
					break;
				case 4:
					changed.Add(member.Key, null);
					break;
				case 1:
					changed.Add(member.Key, Generate(random, 1));
					break;
				default:
					changed.Add(member.Key, Change(random, member.Value));
					break;
			}
		}

		return changed;
	}

	private static string Text(JsonNode? node)
		=> node?.ToJsonString() ?? "null";
}
