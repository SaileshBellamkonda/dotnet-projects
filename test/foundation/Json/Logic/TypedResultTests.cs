// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Json.Logic;

namespace GoldBull.Json.Tests.Logic;

/// <summary>
/// Reading the result of a rule as a value, with the rules of the JMESPath typed results.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TypedResultTests
{
	private static JsonLogicRule Rule(string json)
		=> JsonLogic.Parse(JsonNode.Parse(json));

	private static JsonObject Data(JsonNode? x)
		=> new() { ["x"] = x };

	// The call forms an application writes. Overloads that differ by the out type alone would not compile here.
	[Fact]
	public void EveryMethod_ShouldTakeOutVarAndDiscard()
	{
		JsonLogicRule rule = Rule("""{"+":[1,2]}""");

		Assert.False(rule.TryEvaluateString(null, out var text));
		Assert.False(rule.TryEvaluateBoolean(null, out var flag));
		Assert.True(rule.TryEvaluateInt32(null, out var small));
		Assert.True(rule.TryEvaluateInt64(null, out var large));
		Assert.True(rule.TryEvaluateDouble(null, out var number));
		Assert.True(rule.TryEvaluateDecimal(null, out var exact));
		Assert.False(rule.TryEvaluateString(null, out _));
		Assert.False(rule.TryEvaluateBoolean(null, out _));
		Assert.True(rule.TryEvaluateInt32(null, out _));
		Assert.True(rule.TryEvaluateInt64(null, out _));
		Assert.True(rule.TryEvaluateDouble(null, out _));
		Assert.True(rule.TryEvaluateDecimal(null, out _));
		Assert.Equal((null, false, 3, 3L, 3d, 3m), (text, flag, small, large, number, exact));
	}

	// The engine computes in decimal, which keeps 28 digits of a third.
	[Fact]
	public void AQuotient_ShouldBeReadWithTheDigitsOfTheEngine()
	{
		JsonLogicRule third = Rule("""{"/":[1,3]}""");

		Assert.True(third.TryEvaluateDecimal(null, out decimal exact));
		Assert.True(third.TryEvaluateDouble(null, out double nearest));
		Assert.False(third.TryEvaluateInt32(null, out _));
		Assert.Equal((0.3333333333333333333333333333m, 1d / 3d), (exact, nearest));
	}

	[Fact]
	public void AValueOfTheData_ShouldBeReadAsTheTypeItHas()
	{
		JsonLogicRule rule = Rule("""{"var":"x"}""");

		Assert.True(rule.TryEvaluateString(Data("ann"), out string? name));
		Assert.True(rule.TryEvaluateBoolean(Data(false), out bool flag));
		Assert.True(rule.TryEvaluateInt64(Data(JsonNode.Parse("9007199254740993")), out long large));
		Assert.Equal(("ann", false, 9007199254740993L), (name, flag, large));
		Assert.False(rule.TryEvaluateInt32(Data("1"), out _));
		Assert.False(rule.TryEvaluateString(Data(1), out _));
		Assert.False(rule.TryEvaluateBoolean(Data(1), out _));
		Assert.False(rule.TryEvaluateString(Data(null), out _));
		Assert.False(rule.TryEvaluateInt32(Data(new JsonArray(1)), out _));
		Assert.True(Rule("""{"==":[1,1]}""").TryEvaluateBoolean(null, out bool equal));
		Assert.True(equal);
	}

	// Data built in code, and custom operators, give nodes that hold CLR values.
	[Fact]
	public void AClrValue_ShouldBeReadAsTheJsonItWrites()
	{
		JsonLogicRule rule = Rule("""{"var":"x"}""");

		Assert.True(rule.TryEvaluateDecimal(Data(JsonValue.Create(0.1f)), out decimal tenth));
		Assert.True(rule.TryEvaluateString(Data(JsonValue.Create('x')), out string? letter));
		Assert.True(rule.TryEvaluateString(Data(JsonValue.Create(new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc))), out string? date));
		Assert.Equal((0.1m, "x", "2026-01-02T03:04:05Z"), (tenth, letter, date));
	}

	// NaN is no JSON value. Whether the rule can be evaluated at all is up to the engine; reading adds no other failure.
	[Fact]
	public void NotANumber_ShouldNeverBeReadAsAValue()
	{
		JsonLogicRule rule = Rule("""{"var":"x"}""");
		bool read = false;

		Exception? error = Record.Exception(() => read = rule.TryEvaluateDouble(Data(JsonValue.Create(double.NaN)), out _));

		Assert.False(read);
		Assert.True(error is null or JsonLogicException, error?.GetType().Name);
	}
}
