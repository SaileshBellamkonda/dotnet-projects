// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.AotSmoke;

/// <summary>
/// Exercises JSON Patch and JSON Merge Patch.
/// </summary>
internal static class PatchSteps
{
	/// <summary>Runs the step.</summary>
	internal static void Run()
	{
		SmokeOutput.Section("patch");

		JsonNode document = JsonNode.Parse("""{"name":"ann","tags":["a"]}""")!;
		JsonPatch patch = JsonPatch.Parse("""[{"op":"test","path":"/name","value":"ann"},{"op":"add","path":"/tags/-","value":"b"},{"op":"move","from":"/name","path":"/who"}]""");
		JsonNode? result = patch.Apply(document);
		SmokeOutput.Fact("apply", result, """{"tags":["a","b"],"who":"ann"}""");

		JsonPatch failing = JsonPatch.Parse("""[{"op":"remove","path":"/tags"},{"op":"remove","path":"/missing"}]""");
		bool applied = failing.TryApply(document, out _, out JsonPatchException? error);
		SmokeOutput.Check("a failed apply names the operation", !applied && error?.OperationIndex == 1);

		JsonPatch difference = JsonPatch.CreateDiff(document, result);
		SmokeOutput.Fact("diff", difference.ToJsonArray(), """[{"op":"remove","path":"/name"},{"op":"add","path":"/who","value":"ann"},{"op":"add","path":"/tags/-","value":"b"}]""");
		SmokeOutput.Fact("diff applied", difference.Apply(document), """{"tags":["a","b"],"who":"ann"}""");

		JsonMergePatch merge = JsonMergePatch.Parse(JsonNode.Parse("""{"name":null,"tags":["c"]}"""));
		SmokeOutput.Fact("merge apply", merge.Apply(document), """{"tags":["c"]}""");

		JsonMergePatch merged = JsonMergePatch.CreateDiff(document, result);
		SmokeOutput.Fact("merge diff", merged.ToJsonNode(), """{"name":null,"tags":["a","b"],"who":"ann"}""");
		SmokeOutput.Check("a merge diff refuses a null member", !JsonMergePatch.TryCreateDiff(document, JsonNode.Parse("""{"name":null}"""), out _, out _));
	}
}
