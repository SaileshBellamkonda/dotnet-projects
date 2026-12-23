// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Json.Patch.Internal;

namespace GoldBull.Json.Patch;

/// <summary>
/// Tests computing a JSON Patch from two documents.
/// </summary>
/// <remarks>
/// <para>
/// Which operations a difference gives is a decision of this repository: members are removed, added or changed; arrays are
/// compared by index, with trailing items removed from the end or appended; nothing is moved or copied. What every patch
/// has to do, turn the source into the target, follows from RFC 6902.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PatchDiffTests
{
	private static JsonNode? Node(string json)
		=> JsonNode.Parse(json);

	private static bool Same(JsonNode? first, JsonNode? second)
		=> JsonValueEquality.AreEqual(first, second, new WorkBudget(int.MaxValue));

	[Theory]
	[InlineData("null", "null", "[]")]
	[InlineData("""{"a":1,"b":[{"c":null}]}""", """{"b":[{"c":null}],"a":1.0}""", "[]")]
	[InlineData("""{"a":1}""", """{"a":1,"b":2}""", """[{"op":"add","path":"/b","value":2}]""")]
	[InlineData("""{"a":1}""", """{"a":1,"b":null}""", """[{"op":"add","path":"/b","value":null}]""")]
	[InlineData("""{"b":1,"a":2,"c":3}""", """{"c":3}""", """[{"op":"remove","path":"/a"},{"op":"remove","path":"/b"}]""")]
	[InlineData("""{"a":1}""", """{"a":2}""", """[{"op":"replace","path":"/a","value":2}]""")]
	[InlineData("""{"a":1}""", """{"a":null}""", """[{"op":"replace","path":"/a","value":null}]""")]
	[InlineData("""{"a":{"b":1,"c":2}}""", """{"a":{"b":3,"c":2}}""", """[{"op":"replace","path":"/a/b","value":3}]""")]
	[InlineData("[1]", "[1,2,3]", """[{"op":"add","path":"/-","value":2},{"op":"add","path":"/-","value":3}]""")]
	[InlineData("[1,2,3]", "[1]", """[{"op":"remove","path":"/2"},{"op":"remove","path":"/1"}]""")]
	[InlineData("[1,2,3]", "[1,9,3]", """[{"op":"replace","path":"/1","value":9}]""")]
	[InlineData("""{"a":{}}""", """{"a":[]}""", """[{"op":"replace","path":"/a","value":[]}]""")]
	[InlineData("""{"a":1}""", """{"a":{"x":1}}""", """[{"op":"replace","path":"/a","value":{"x":1}}]""")]
	[InlineData("1", "\"1\"", """[{"op":"replace","path":"","value":"1"}]""")]
	[InlineData("{}", "[]", """[{"op":"replace","path":"","value":[]}]""")]
	[InlineData("null", """{"a":null}""", """[{"op":"replace","path":"","value":{"a":null}}]""")]
	[InlineData("""{"a":1}""", "null", """[{"op":"replace","path":"","value":null}]""")]
	[InlineData("""{"a/b":1,"m~n":2,"":3}""", "{}", """[{"op":"remove","path":"/"},{"op":"remove","path":"/a~1b"},{"op":"remove","path":"/m~0n"}]""")]
	public void CreateDiff_ShouldGiveTheOperationsThatTurnTheSourceIntoTheTarget(string source, string target, string expected)
	{
		JsonNode? before = Node(source);

		JsonPatch patch = JsonPatch.CreateDiff(before, Node(target));

		Assert.Equal(expected, patch.ToJsonArray().ToJsonString());
		Assert.True(Same(Node(target), patch.Apply(before)));
	}

	// The target is copied into the patch, so later changes of it do not reach the patch.
	[Fact]
	public void CreateDiff_ShouldKeepNothingOfTheDocuments()
	{
		JsonNode target = Node("""{"v":{"n":1}}""")!;

		JsonPatch patch = JsonPatch.CreateDiff(new JsonObject(), target);
		target["v"]!["n"] = 2;

		Assert.Equal("""{"v":{"n":1}}""", patch.Apply(new JsonObject())!.ToJsonString());
	}

	// Names are compared code point by code point, also on an object that ignores case.
	[Fact]
	public void CreateDiff_FromACaseInsensitiveObject_ShouldRenameTheMember()
	{
		JsonObject source = new(new JsonNodeOptions { PropertyNameCaseInsensitive = true }) { ["name"] = 1 };

		JsonPatch patch = JsonPatch.CreateDiff(source, Node("""{"NAME":1}"""));

		Assert.Equal("""[{"op":"remove","path":"/name"},{"op":"add","path":"/NAME","value":1}]""", patch.ToJsonArray().ToJsonString());
		Assert.Equal("""{"NAME":1}""", patch.Apply(source)!.ToJsonString());
	}

	// An object that ignores case cannot hold both casings, so no patch could be applied to it.
	[Theory]
	[InlineData("""{"a":1}""", """{"a":1,"A":2}""")]
	[InlineData("{}", """{"a":1,"A":2}""")]
	[InlineData("""{"x":[{"a":1}]}""", """{"x":[{"a":1,"A":2}]}""")]
	public void CreateDiff_AddingASecondCasingToACaseInsensitiveObject_ShouldFail(string source, string target)
	{
		JsonNode before = JsonNode.Parse(source, new JsonNodeOptions { PropertyNameCaseInsensitive = true })!;

		Assert.Throws<JsonPatchException>(() => JsonPatch.CreateDiff(before, Node(target)));
	}

	// A member that is new brings the options of the target with it.
	[Fact]
	public void CreateDiff_AddingAnObjectWithTwoCasings_ShouldGiveAPatchThatApplies()
	{
		JsonObject source = new(new JsonNodeOptions { PropertyNameCaseInsensitive = true });

		JsonPatch patch = JsonPatch.CreateDiff(source, Node("""{"x":{"a":1,"A":2}}"""));

		Assert.Equal("""{"x":{"a":1,"A":2}}""", patch.Apply(source)!.ToJsonString());
	}

	[Fact]
	public void CreateDiff_WithMoreOperationsThanAllowed_ShouldFail()
	{
		JsonPatchOptions options = new() { MaxOperations = 2 };

		Assert.Equal(2, JsonPatch.CreateDiff(Node("[]"), Node("[1,2]"), options).Operations.Count);
		JsonPatchException thrown = Assert.Throws<JsonPatchException>(() => JsonPatch.CreateDiff(Node("[]"), Node("[1,2,3]"), options));
		Assert.Equal(-1, thrown.OperationIndex);
	}

	[Theory]
	[InlineData("[[[1]]]", "null")]
	[InlineData("null", "[[[1]]]")]
	public void CreateDiff_WithADocumentDeeperThanAllowed_ShouldFail(string source, string target)
		=> Assert.Throws<JsonPatchException>(() => JsonPatch.CreateDiff(Node(source), Node(target), new() { MaxDocumentDepth = 2 }));

	// Built with a loop and never handed to a recursive method.
	[Fact]
	public void CreateDiff_WithAVeryDeepDocument_ShouldFailWithoutExhaustingTheStack()
	{
		JsonNode deep = JsonValue.Create(1);
		for (int level = 0; level < 100_000; level++)
		{
			deep = new JsonArray(deep);
		}

		Exception? thrown = Record.Exception(() => _ = JsonPatch.CreateDiff(deep, null));

		Assert.True(thrown is JsonPatchException, thrown?.GetType().Name ?? "nothing was thrown");
	}

	[Fact]
	public void CreateDiff_BeyondTheWorkLimit_ShouldFail()
		=> Assert.Throws<JsonPatchException>(() => JsonPatch.CreateDiff(Node("[1,2,3]"), Node("[1,2,3]"), new() { MaxWork = 5 }));

	[Fact]
	public void CreateDiff_WithALimitBelowOne_ShouldThrow()
		=> Assert.Throws<ArgumentOutOfRangeException>(() => JsonPatch.CreateDiff(null, null, new() { MaxWork = 0 }));

	// A repeated name cannot be read; a name with half a surrogate pair, or one too long, has no JSON Pointer.
	[Theory]
	[InlineData("""{"o":{"a":1,"a":2}}""", "{}")]
	[InlineData("{}", """{"o":{"a":1,"a":2}}""")]
	[InlineData("""{"\uD800":1}""", "{}")]
	public void CreateDiff_WithContentThatCannotBeRead_ShouldFailAsAPatch(string source, string target)
		=> Assert.Throws<JsonPatchException>(() => JsonPatch.CreateDiff(Node(source), Node(target)));

	[Fact]
	public void CreateDiff_WithANameTooLongForAPointer_ShouldFailAsAPatch()
	{
		JsonObject source = new() { [new string('a', JsonPointer.MaxLength)] = 1 };

		Assert.Throws<JsonPatchException>(() => JsonPatch.CreateDiff(source, new JsonObject()));
	}

	// The seed is fixed, so a failure happens again.
	[Fact]
	[SuppressMessage("Security", "CA5394:Do not use insecure randomness", Justification = "A repeatable sequence of test input, not a secret.")]
	public void CreateDiff_OfGeneratedDocuments_ShouldAlwaysGiveTheTarget()
	{
		Random random = new(6902);
		int operations = 0;

		for (int number = 0; number < 300; number++)
		{
			JsonNode? source = Generate(random, 4);

			// Half of the targets are the source with parts replaced, so that the two have much in common.
			JsonNode? target = number % 2 == 0 ? Generate(random, 4) : Change(random, source);
			string before = source?.ToJsonString() ?? "null";

			JsonPatch patch = JsonPatch.CreateDiff(source, target);
			JsonPatch written = JsonPatch.Parse(patch.ToJsonArray());
			string text = before + " to " + (target?.ToJsonString() ?? "null");

			Assert.True(Same(target, patch.Apply(source)), text);
			Assert.True(Same(target, written.Apply(source)), text);
			Assert.Equal(before, source?.ToJsonString() ?? "null");
			operations += patch.Operations.Count;
		}

		Assert.True(operations > 300);
	}

	[SuppressMessage("Security", "CA5394:Do not use insecure randomness", Justification = "A repeatable sequence of test input, not a secret.")]
	private static JsonNode? Generate(Random random, int depth)
	{
		string[] names = ["a", "b", "A", "a/b", "m~n", "", "-", "0"];
		switch (random.Next(depth == 0 ? 4 : 8))
		{
			case 0:
				return null;
			case 1:
				return JsonValue.Create(random.Next(3));
			case 2:
				return JsonValue.Create(names[random.Next(names.Length)]);
			case 3:
				return JsonValue.Create(random.Next(2) == 0);
			case 4 or 5:
				return new JsonArray([.. Enumerable.Range(0, random.Next(5)).Select(_ => Generate(random, depth - 1))]);
			default:
				JsonObject members = [];
				for (int count = random.Next(5); count > 0; count--)
				{
					members[names[random.Next(names.Length)]] = Generate(random, depth - 1);
				}

				return members;
		}
	}

	[SuppressMessage("Security", "CA5394:Do not use insecure randomness", Justification = "A repeatable sequence of test input, not a secret.")]
	private static JsonNode? Change(Random random, JsonNode? node)
	{
		if (random.Next(6) == 0)
		{
			return Generate(random, 2);
		}

		switch (node)
		{
			case JsonArray items:
				JsonArray changed = new([.. items.Select(item => Change(random, item))]);
				if (random.Next(3) == 0)
				{
					changed.Add(Generate(random, 2));
				}

				return changed;
			case JsonObject members:
				JsonObject copy = [];
				foreach (KeyValuePair<string, JsonNode?> member in members)
				{
					if (random.Next(5) != 0)
					{
						copy[member.Key] = Change(random, member.Value);
					}
				}

				return copy;
			default:
				return node?.DeepClone();
		}
	}
}
