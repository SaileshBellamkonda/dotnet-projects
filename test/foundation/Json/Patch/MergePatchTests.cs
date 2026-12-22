// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Json.Patch;

namespace GoldBull.Json.Tests.Patch;

/// <summary>
/// Applying a merge patch. Each case of <c>rfc7396.json</c> names where its expectation comes from; the rows of RFC 7396 are
/// typed again.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class MergePatchTests
{
	private static JsonElement[] Cases()
	{
		using JsonDocument document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Patch", "Cases", "rfc7396.json")));
		return [.. document.RootElement.EnumerateArray().Select(item => item.Clone())];
	}

	public static TheoryData<int, string> Rows()
	{
		TheoryData<int, string> rows = [];
		JsonElement[] cases = Cases();
		for (int index = 0; index < cases.Length; index++)
		{
			rows.Add(index, cases[index].GetProperty("source").GetString()!);
		}

		return rows;
	}

	[Theory]
	[MemberData(nameof(Rows))]
	public void Apply_WithACase_ShouldGiveTheResultAndLeaveTheInputs(int index, string source)
	{
		JsonElement item = Cases()[index];
		JsonNode? target = JsonNode.Parse(item.GetProperty("target").GetRawText());
		JsonNode? document = JsonNode.Parse(item.GetProperty("patch").GetRawText());
		string before = Text(target);
		string patchBefore = Text(document);

		JsonNode? result = JsonMergePatch.Parse(document).Apply(target);

		Assert.True(JsonNode.DeepEquals(JsonNode.Parse(item.GetProperty("result").GetRawText()), result), $"{source}: got {Text(result)}");
		Assert.Equal(before, Text(target));
		Assert.Equal(patchBefore, Text(document));
	}

	[Fact]
	public void Apply_Twice_ShouldGiveSeparateTrees()
	{
		JsonNode document = JsonNode.Parse("""{"a":{"b":[1]}}""")!;
		JsonMergePatch patch = JsonMergePatch.Parse(document);
		document["a"]!["b"]!.AsArray().Add(2);
		JsonNode target = JsonNode.Parse("""{"c":{"d":1}}""")!;

		JsonNode first = patch.Apply(target)!;
		first["a"]!["b"]!.AsArray().Add(3);
		first["c"]!["d"] = 4;

		Assert.Equal("""{"c":{"d":1},"a":{"b":[1]}}""", Text(patch.Apply(target)));
		Assert.Equal("""{"c":{"d":1}}""", Text(target));
		Assert.Equal("""{"a":{"b":[1]}}""", Text(patch.ToJsonNode()));
	}

	// RFC 8259 names are sequences of code points, so names that differ in case are different members.
	[Theory]
	[InlineData("""{"A":1}""", """{"a":null}""", """{"A":1}""")]
	[InlineData("""{"A":1}""", """{"A":null,"a":2}""", """{"a":2}""")]
	[InlineData("""{"A":1}""", """{"a":2,"A":null}""", """{"a":2}""")]
	public void Apply_WithACaseInsensitiveTarget_ShouldMatchNamesExactly(string target, string patch, string expected)
	{
		JsonNode document = JsonNode.Parse(target, new JsonNodeOptions { PropertyNameCaseInsensitive = true })!;

		Assert.Equal(expected, Text(JsonMergePatch.Parse(JsonNode.Parse(patch)).Apply(document)));
	}

	[Fact]
	public void Apply_AddingASecondCasingToACaseInsensitiveObject_ShouldFail()
	{
		JsonNode document = JsonNode.Parse("""{"A":1}""", new JsonNodeOptions { PropertyNameCaseInsensitive = true })!;
		JsonMergePatch patch = JsonMergePatch.Parse(JsonNode.Parse("""{"a":2}"""));

		Assert.Throws<JsonPatchException>(() => patch.Apply(document));
	}

	private static string Text(JsonNode? node)
		=> node?.ToJsonString() ?? "null";
}
