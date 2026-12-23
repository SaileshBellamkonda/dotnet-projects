// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Json.JmesPath;
using GoldBull.Json.Logic;

namespace GoldBull.Json.AotSmoke;

/// <summary>
/// Exercises the typed result helpers.
/// </summary>
internal static class TypedResultSteps
{
	/// <summary>Runs the step.</summary>
	internal static void Run()
	{
		SmokeOutput.Section("typed results");

		JsonNode document = JsonNode.Parse("""{"name":"ann","age":30}""")!;
		bool named = JmesPathExpression.Parse("name").TryEvaluateString(document, out string? name);
		SmokeOutput.Check("a string result", named && name == "ann");
		bool aged = JmesPathExpression.Parse("age").TryEvaluateInt32(document, out int age);
		SmokeOutput.Check("an integer result", aged && age == 30);
		bool adult = JsonLogic.Parse(JsonNode.Parse("""{">":[{"var":"age"},18]}""")).TryEvaluateBoolean(document, out bool isAdult);
		SmokeOutput.Check("a boolean result", adult && isAdult);
	}
}
