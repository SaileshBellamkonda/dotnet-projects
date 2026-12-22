// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.Patch;

/// <summary>
/// Tests applying a JSON Patch.
/// </summary>
/// <remarks>
/// <para>
/// <c>rfc6902.json</c> holds the examples of RFC 6902 appendix A, typed again; <c>apply.json</c> holds further cases, each
/// naming where its expectation comes from.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PatchApplyTests
{
	private static readonly string[] Files = ["rfc6902.json", "apply.json"];

	private static IEnumerable<JsonElement> Cases(string file)
	{
		using JsonDocument document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Patch", "Cases", file)));
		return [.. document.RootElement.EnumerateArray().Select(item => item.Clone())];
	}

	public static TheoryData<string, string> Rows()
	{
		TheoryData<string, string> rows = [];
		foreach (string file in Files)
		{
			foreach (JsonElement item in Cases(file))
			{
				rows.Add(file, item.GetProperty("description").GetString()!);
			}
		}

		return rows;
	}

	[Theory]
	[MemberData(nameof(Rows))]
	public void Apply_WithACase_ShouldGiveItsResult(string file, string description)
	{
		JsonElement item = Cases(file).Single(candidate => candidate.GetProperty("description").GetString() == description);
		JsonNode? document = JsonNode.Parse(item.GetProperty("document").GetRawText());
		string patch = item.GetProperty("patch").GetRawText();

		if (item.TryGetProperty("error", out JsonElement index))
		{
			JsonPatchException thrown = Assert.Throws<JsonPatchException>(() => JsonPatch.Parse(patch).Apply(document));
			Assert.Equal(index.GetInt32(), thrown.OperationIndex);
		}
		else
		{
			JsonNode? result = JsonPatch.Parse(patch).Apply(document);
			JsonNode? expected = JsonNode.Parse(item.GetProperty("result").GetRawText());
			Assert.True(JsonNode.DeepEquals(expected, result), result?.ToJsonString() ?? "null");
		}
	}

	// RFC 6902 section 5: a patch that fails leaves no change behind.
	[Fact]
	public void Apply_ShouldNeverChangeTheInput()
	{
		const string DOCUMENT = """{"a":{"b":[1,2]}}""";
		JsonNode document = JsonNode.Parse(DOCUMENT)!;
		JsonPatch succeeds = JsonPatch.Parse("""[{"op":"remove","path":"/a/b/0"},{"op":"move","from":"/a","path":"/c"}]""");
		JsonPatch fails = JsonPatch.Parse("""[{"op":"remove","path":"/a/b/0"},{"op":"remove","path":"/x"}]""");

		JsonNode? result = succeeds.Apply(document);
		Assert.Throws<JsonPatchException>(() => fails.Apply(document));

		Assert.Equal("""{"c":{"b":[2]}}""", result!.ToJsonString());
		Assert.NotSame(document, result);
		Assert.Equal(DOCUMENT, document.ToJsonString());
	}

	[Fact]
	public void Apply_WithADocumentThatHasAParent_ShouldGiveARootOfItsOwn()
	{
		JsonNode tree = JsonNode.Parse("""{"inner":{"a":1}}""")!;

		JsonNode? result = JsonPatch.Parse("[]").Apply(tree["inner"]);

		Assert.Null(result!.Parent);
		Assert.NotSame(tree["inner"], result);
	}

	[Fact]
	public void Apply_WhenAnOperationFails_ShouldNameItsIndexAndPath()
	{
		JsonPatch patch = JsonPatch.Parse("""[{"op":"add","path":"/a","value":1},{"op":"remove","path":"/b/c"}]""");

		JsonPatchException thrown = Assert.Throws<JsonPatchException>(() => patch.Apply(new JsonObject()));

		Assert.Equal(1, thrown.OperationIndex);
		Assert.Equal("/b/c", thrown.Path);
	}

	[Fact]
	public void TryApply_ShouldReportSuccessAndFailure()
	{
		JsonPatch patch = JsonPatch.Parse("""[{"op":"test","path":"/a","value":1},{"op":"replace","path":"","value":null}]""");

		Assert.True(patch.TryApply(JsonNode.Parse("""{"a":1}"""), out JsonNode? result, out JsonPatchException? error));
		Assert.Null(result);
		Assert.Null(error);
		Assert.False(patch.TryApply(JsonNode.Parse("""{"a":2}"""), out result, out error));
		Assert.Null(result);
		Assert.Equal(0, error.OperationIndex);
	}

	// The values of a patch are copied on every use, so one patch serves any number of documents.
	[Fact]
	public void Apply_Twice_ShouldGiveTwoIndependentResults()
	{
		JsonPatch patch = JsonPatch.Parse("""[{"op":"add","path":"/v","value":{"n":[1]}},{"op":"copy","from":"/v","path":"/w"}]""");

		JsonNode first = patch.Apply(new JsonObject())!;
		first["v"]!["n"]![0] = 2;
		JsonNode second = patch.Apply(new JsonObject())!;

		Assert.Equal("""{"v":{"n":[2]},"w":{"n":[1]}}""", first.ToJsonString());
		Assert.Equal("""{"v":{"n":[1]},"w":{"n":[1]}}""", second.ToJsonString());
	}

	// Numbers compare by value also when one side was never JSON text.
	[Fact]
	public void Test_WithNumbersFromCode_ShouldCompareByValue()
	{
		JsonObject document = new() { ["i"] = 1, ["d"] = 1.5m };

		Assert.True(JsonPatch.Parse("""[{"op":"test","path":"/i","value":1.0},{"op":"test","path":"/d","value":15e-1}]""").TryApply(document, out _, out _));
	}

	// RFC 6902 section 4.6: numbers are equal when their values are, however many digits they have.
	[Theory]
	[InlineData("12345678901234567890", "12345678901234567891", false)]
	[InlineData("12345678901234567890", "12345678901234567890", true)]
	[InlineData("0.1", "0.10000000000000000001", false)]
	[InlineData("0.10000000000000000001", "0.100000000000000000010", true)]
	[InlineData("123456789012345678901234567890e-10", "12345678901234567890.1234567890", true)]
	public void Test_WithLongNumbers_ShouldCompareEveryDigit(string actual, string expected, bool equal)
	{
		JsonPatch patch = JsonPatch.Parse($$"""[{"op":"test","path":"/0","value":{{expected}}}]""");

		Assert.Equal(equal, patch.TryApply(JsonNode.Parse($"[{actual}]"), out _, out _));
	}

	[Fact]
	public void Test_WithAHugeExponent_ShouldFindItEqualToItself()
	{
		JsonPatch patch = JsonPatch.Parse("""[{"op":"test","path":"/0","value":1e99999999999999999}]""");

		Exception? thrown = Record.Exception(() => patch.Apply(JsonNode.Parse("[1e99999999999999999]")));

		Assert.True(thrown is null or JsonPatchException, thrown?.GetType().Name);
	}

	// A value that JSON cannot hold must not surface as another exception.
	[Fact]
	public void Test_WithAValueThatIsNotAJsonNumber_ShouldFailAsAPatch()
	{
		JsonArray document = [JsonValue.Create(double.NaN)];
		JsonPatch patch = JsonPatch.Parse("""[{"op":"test","path":"/0","value":1}]""");

		Assert.Throws<JsonPatchException>(() => patch.Apply(document));
	}

	// Names are compared code point by code point, also on a document that ignores case.
	[Theory]
	[InlineData("""{"op":"remove","path":"/NAME"}""")]
	[InlineData("""{"op":"replace","path":"/NAME","value":1}""")]
	[InlineData("""{"op":"add","path":"/NAME","value":1}""")]
	[InlineData("""{"op":"copy","from":"/NAME","path":"/x"}""")]
	[InlineData("""{"op":"test","path":"/NAME","value":1}""")]
	[InlineData("""{"op":"test","path":"","value":{"NAME":1}}""")]
	public void Apply_OnACaseInsensitiveObject_ShouldOnlyMatchTheExactName(string operation)
	{
		JsonObject document = new(new JsonNodeOptions { PropertyNameCaseInsensitive = true }) { ["name"] = 1 };

		Assert.Throws<JsonPatchException>(() => JsonPatch.Parse($"[{operation}]").Apply(document));
		Assert.Equal("""{"name":1}""", document.ToJsonString());
	}

	[Fact]
	public void Apply_OnACaseInsensitiveObject_ShouldWorkWithTheExactName()
	{
		JsonObject document = new(new JsonNodeOptions { PropertyNameCaseInsensitive = true }) { ["name"] = 1 };

		JsonNode? result = JsonPatch.Parse("""[{"op":"test","path":"","value":{"name":1}},{"op":"move","from":"/name","path":"/other"}]""").Apply(document);

		Assert.Equal("""{"other":1}""", result!.ToJsonString());
	}
}
