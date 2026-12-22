// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Json.Logic;

namespace GoldBull.Json.AotSmoke;

/// <summary>
/// Exercises the opt-in JSON Logic extension operators.
/// </summary>
internal static class ExtensionSteps
{
	/// <summary>Runs the step.</summary>
	internal static void Run()
	{
		SmokeOutput.Section("logic extensions");

		JsonLogicEngine engine = new(options: new() { EnableExtensions = true });
		JsonNode data = JsonNode.Parse("""{"user":{"name":"ann","tags":["a","b"]}}""")!;
		JsonNode? Apply(string rule) => engine.Parse(rule).Evaluate(data);

		SmokeOutput.Fact("val", Apply("""{"val":["user","tags",1]}"""), "\"b\"");
		SmokeOutput.Fact("exists", Apply("""{"exists":["user","age"]}"""), "false");
		SmokeOutput.Fact("try", Apply("""{"try":[{"throw":"missing"},{"cat":["no ",{"val":"type"}]}]}"""), "\"no missing\"");
		SmokeOutput.Fact("length", Apply("""{"length":{"val":["user","tags"]}}"""), "2");
		SmokeOutput.Fact("sort", Apply("""{"sort":[{"val":["user","tags"]},false]}"""), "[\"b\",\"a\"]");
		SmokeOutput.Fact("slice", Apply("""{"slice":[{"val":["user","name"]},1]}"""), "\"nn\"");
		SmokeOutput.Fact("round", Apply("""{"round":[2.345,2]}"""), "2.35");
		SmokeOutput.Check("the default engine does not know val", !JsonLogicEngine.Default.IsOperator("val"));
	}
}
