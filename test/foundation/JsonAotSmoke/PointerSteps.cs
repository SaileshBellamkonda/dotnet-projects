// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.AotSmoke;

/// <summary>
/// Exercises JSON Pointer: parsing, the URI fragment form, reading, setting and removing.
/// </summary>
internal static class PointerSteps
{
	private const string DOCUMENT = """{"a/b":[1,2],"m~n":{"x":"y"}}""";

	/// <summary>Runs the step.</summary>
	internal static void Run()
	{
		SmokeOutput.Section("pointer");

		JsonNode document = JsonNode.Parse(DOCUMENT)!;
		SmokeOutput.Fact("get", JsonPointer.Parse("/m~0n/x").Get(document), "\"y\"");
		SmokeOutput.Fact("uri fragment", JsonValue.Create(JsonPointer.Create(["c d", "e/f"]).ToUriFragment()), "\"#/c%20d/e~1f\"");

		SmokeOutput.Check("set appends to an array", JsonPointer.Parse("/a~1b/-").TrySet(document, JsonValue.Create(3)));
		SmokeOutput.Check("set copies a value of the document", JsonPointer.Parse("/copy").TrySet(document, JsonPointer.Parse("/m~0n").Get(document)));
		SmokeOutput.Check("remove takes an array item away", JsonPointer.Parse("/a~1b/0").TryRemove(document));
		SmokeOutput.Fact("changed document", document, """{"a/b":[2,3],"m~n":{"x":"y"},"copy":{"x":"y"}}""");

		SmokeOutput.Check("a text without a leading slash is rejected", !JsonPointer.TryParse("a", out _, out _));
	}
}
