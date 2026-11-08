// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Json.AotSmoke;

/// <summary>
/// Exercises the JsonLogic engine: the built-in operators, the text operators and their regular expressions, and a custom operator with and without dependency injection.
/// </summary>
internal static class JsonLogicSteps
{
	private const string REPEAT_RULE = """{"repeat":["ab",3]}""";

	private const string ALIAS_RULE = """{"yell":["hello"]}""";

	/// <summary>Runs the step.</summary>
	internal static void Run()
	{
		SmokeOutput.Section("jsonlogic");

		IJsonLogicEngine engine = JsonLogicEngine.Default;
		SmokeOutput.Fact("sum", Apply(engine, """{"+":[1,2,3]}""", null), "6");
		SmokeOutput.Fact("if", Apply(engine, """{"if":[{">":[{"var":"a"},1]},"big","small"]}""", """{"a":2}"""), "\"big\"");
		SmokeOutput.Fact("map", Apply(engine, """{"map":[{"var":"xs"},{"*":[{"var":""},2]}]}""", """{"xs":[1,2,3]}"""), "[2,4,6]");
		SmokeOutput.Fact("cat", Apply(engine, """{"cat":["a","b"]}""", null), "\"ab\"");
		SmokeOutput.Fact("in", Apply(engine, """{"in":["b","abc"]}""", null), "true");
		SmokeOutput.Fact("regex", Apply(engine, """{"~=":["abc","^a.c$"]}""", null), "true");
		SmokeOutput.Fact("extract", Apply(engine, """{"extract":["Error code: E42 happened","Error code:\\s*(\\w+)"]}""", null), "\"E42\"");
		SmokeOutput.Fact("replace", Apply(engine, """{"replace":["item 42","\\d+","#"]}""", null), "\"item #\"");

		string excluded = JsonLogicTextTransforms.ExcludeLines("a\nb\nc", TextLineMatchMode.Contains, "b");
		SmokeOutput.Fact("text transform exclude lines", JsonValue.Create(excluded.Replace('\n', '|')), "\"a|c\"");

		IJsonLogicEngine byHand = new JsonLogicEngine([new RepeatOperator(), new ShoutOperator()]);
		SmokeOutput.Fact("custom operator without DI", Apply(byHand, REPEAT_RULE, null), "\"ababab\"");
		SmokeOutput.Fact("custom operator alias without DI", Apply(byHand, ALIAS_RULE, null), "\"HELLO\"");

		using ServiceProvider byType = new ServiceCollection().AddJsonLogicOperator<RepeatOperator>().BuildServiceProvider();
		SmokeOutput.Fact("custom operator by type", Apply(byType.GetRequiredService<IJsonLogicEngine>(), REPEAT_RULE, null), "\"ababab\"");

		using ServiceProvider byInstance = new ServiceCollection().AddJsonLogicOperator(new ShoutOperator()).BuildServiceProvider();
		SmokeOutput.Fact("custom operator by instance", Apply(byInstance.GetRequiredService<IJsonLogicEngine>(), ALIAS_RULE, null), "\"HELLO\"");

		SmokeOutput.Check("the default engine does not know the custom operator", Rejects(engine, REPEAT_RULE));
		SmokeOutput.Check("an unknown operator is rejected", Rejects(byHand, """{"nope":[1]}"""));
		SmokeOutput.Check("the container hands out one engine", ReferenceEquals(byType.GetRequiredService<IJsonLogicEngine>(), byType.GetRequiredService<IJsonLogicEngine>()));
	}

	private static JsonNode? Apply(IJsonLogicEngine engine, string rule, string? data)
		=> engine.Parse(rule).Evaluate(data is null ? null : JsonNode.Parse(data));

	private static bool Rejects(IJsonLogicEngine engine, string rule)
	{
		try
		{
			_ = engine.Parse(rule).Evaluate();
			return false;
		}
		catch (JsonLogicException)
		{
			return true;
		}
	}
}
