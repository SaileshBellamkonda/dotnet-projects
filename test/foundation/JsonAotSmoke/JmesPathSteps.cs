// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Json.AotSmoke;

/// <summary>
/// Exercises the JMESPath engine: built-in expressions and functions, and a custom function with and without dependency injection.
/// </summary>
internal static class JmesPathSteps
{
	private const string PEOPLE = """{"people":[{"name":"ann","age":30},{"name":"bob","age":15},{"name":"cy","age":41}]}""";

	private const string NAME = """{"name":"abc"}""";

	/// <summary>Runs the step.</summary>
	internal static void Run()
	{
		SmokeOutput.Section("jmespath");

		IJmesPathEngine engine = JmesPathEngine.Default;
		SmokeOutput.Fact("filter", Evaluate(engine, "people[?age > `20`].name", PEOPLE), "[\"ann\",\"cy\"]");
		SmokeOutput.Fact("sort_by", Evaluate(engine, "sort_by(people, &age)[0].name", PEOPLE), "\"bob\"");
		SmokeOutput.Fact("length", Evaluate(engine, "length(people)", PEOPLE), "3");
		SmokeOutput.Fact("sum", Evaluate(engine, "sum(people[].age)", PEOPLE), "86");
		SmokeOutput.Fact("round", Evaluate(engine, "round(`1.005`, `2`)", PEOPLE), "1.01");
		SmokeOutput.Fact("pow", Evaluate(engine, "pow(`2`, `10`)", PEOPLE), "1024");
		SmokeOutput.Fact("sqrt", Evaluate(engine, "sqrt(`16`)", PEOPLE), "4");
		SmokeOutput.Fact("index_of", Evaluate(engine, "index_of(people[].name, 'cy')", PEOPLE), "2");
		SmokeOutput.Fact("unique", Evaluate(engine, "unique(`[1,1.0,2]`)", PEOPLE), "[1,2]");
		SmokeOutput.Fact("chunk", Evaluate(engine, "chunk(people[].name, `2`)", PEOPLE), "[[\"ann\",\"bob\"],[\"cy\"]]");
		SmokeOutput.Fact("range", Evaluate(engine, "range(`0`, length(people))", PEOPLE), "[0,1,2]");
		SmokeOutput.Fact("pick", Evaluate(engine, "pick(people[0], ['name'])", PEOPLE), "{\"name\":\"ann\"}");
		SmokeOutput.Fact("omit", Evaluate(engine, "omit(people[0], ['name'])", PEOPLE), "{\"age\":30}");
		SmokeOutput.Fact("flatten_deep", Evaluate(engine, "flatten_deep(`[1,[2,[3]]]`)", PEOPLE), "[1,2,3]");

		IJmesPathEngine byHand = new JmesPathEngine([new ExclaimFunction(), new TotalByFunction()]);
		SmokeOutput.Fact("custom function without DI", Evaluate(byHand, "exclaim(name)", NAME), "\"abc!\"");
		SmokeOutput.Fact("custom function with an expression argument without DI", Evaluate(byHand, "total_by(people, &age)", PEOPLE), "86");

		using ServiceProvider byInstance = new ServiceCollection().AddJmesPathFunction(new ExclaimFunction()).BuildServiceProvider();
		SmokeOutput.Fact("custom function by instance", Evaluate(byInstance.GetRequiredService<IJmesPathEngine>(), "exclaim(name)", NAME), "\"abc!\"");

		using ServiceProvider byType = new ServiceCollection().AddJmesPathFunction<TotalByFunction>().BuildServiceProvider();
		SmokeOutput.Fact("custom function by type", Evaluate(byType.GetRequiredService<IJmesPathEngine>(), "total_by(people, &age)", PEOPLE), "86");

		SmokeOutput.Check("the default engine does not know the custom function", Rejects(engine, "exclaim(name)", NAME));
		SmokeOutput.Check("an invalid expression is rejected", Rejects(byHand, "people[?", PEOPLE));
		SmokeOutput.Check("the container hands out one engine", ReferenceEquals(byType.GetRequiredService<IJmesPathEngine>(), byType.GetRequiredService<IJmesPathEngine>()));
		SmokeOutput.Check("cache: same instance", ReferenceEquals(byType.GetRequiredService<IJmesPathEngine>().Parse("people[0].name"), byType.GetRequiredService<IJmesPathEngine>().Parse("people[0].name")));

		JmesPathAnalysis analysis = byType.GetRequiredService<IJmesPathEngine>().Parse("sort_by(people, &abs(age))").Analysis;
		SmokeOutput.Fact("analysis functions", new JsonArray([.. analysis.Functions.Select(name => (JsonNode?)JsonValue.Create(name))]), "[\"abs\",\"sort_by\"]");
		SmokeOutput.Check("analysis: reads the document", !analysis.IsConstant);
	}

	private static JsonNode? Evaluate(IJmesPathEngine engine, string expression, string document)
		=> engine.Parse(expression).Evaluate(JsonNode.Parse(document));

	private static bool Rejects(IJmesPathEngine engine, string expression, string document)
	{
		try
		{
			_ = Evaluate(engine, expression, document);
			return false;
		}
		catch (JmesPathException)
		{
			return true;
		}
	}
}
