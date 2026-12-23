// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.Logic;

/// <summary>
/// Large and hostile input for the extension operators, and where their failures are reported.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ExtensionLimitTests
{
	private static readonly JsonLogicEngine _engine = new(options: new() { EnableExtensions = true });

	private static JsonObject Numbers(int count)
		=> new() { ["a"] = new JsonArray([.. Enumerable.Range(0, count).Select(number => (JsonNode)(count - number))]) };

	[Fact]
	public void Sort_OfALargeArray_ShouldFailByTheWorkLimitBeforeItAllocates()
	{
		JsonLogicRule rule = _engine.Parse("""{"sort":{"var":"a"}}""");
		JsonObject data = Numbers(100_000);
		Assert.Throws<JsonLogicException>(() => rule.Evaluate(data));

		long before = GC.GetAllocatedBytesForCurrentThread();
		JsonLogicException exception = Assert.Throws<JsonLogicException>(() => rule.Evaluate(data));
		long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

		Assert.Contains("work", exception.Message, StringComparison.Ordinal);
		// The keys alone would take several megabytes.
		Assert.InRange(allocated, 0, 500_000);
	}

	// A sort costs about n log n work units, so the default limit lies between these two.
	[Fact]
	public void Sort_ShouldFitTheDefaultWorkLimitUpToAboutFiftyThousandItems()
	{
		JsonLogicRule rule = _engine.Parse("""{"sort":{"var":"a"}}""");

		JsonArray sorted = rule.Evaluate(Numbers(50_000))!.AsArray();

		Assert.Equal(1, sorted[0]!.GetValue<int>());
		Assert.Throws<JsonLogicException>(() => rule.Evaluate(Numbers(65_000)));
	}

	[Fact]
	public void Sort_OfLongTexts_ShouldPayForTheirLength()
	{
		JsonLogicRule rule = _engine.Parse("""{"sort":{"var":"a"}}""");
		string text = new('a', 200_000);
		JsonObject data = new() { ["a"] = new JsonArray([.. Enumerable.Range(0, 10).Select(_ => (JsonNode)text)]) };

		Assert.Throws<JsonLogicException>(() => rule.Evaluate(data));
	}

	// Arrays compare equal without being read, so their depth does not matter.
	[Fact]
	public void Sort_OfDeeplyNestedItems_ShouldNotReadThem()
	{
		JsonNode Deep()
		{
			JsonNode node = new JsonArray();
			for (int level = 0; level < 100_000; level++)
			{
				node = new JsonArray(node);
			}

			return node;
		}

		JsonNode? result = _engine.Parse("""{"length":{"sort":{"var":"a"}}}""").Evaluate(new JsonObject { ["a"] = new JsonArray(Deep(), Deep()) });

		Assert.Equal("2", result!.ToJsonString());
	}

	// NaN and the infinities have a place in the order, although each of them is written as null.
	[Fact]
	public void Sort_ShouldPlaceTheInfinitiesAroundTheNumbers()
	{
		JsonNode? result = _engine.Parse("""{"sort":[[1,{"/":[1,0]},{"/":[-1,0]}]]}""").Evaluate();

		Assert.Equal("[null,1,null]", result!.ToJsonString());
	}

	[Fact]
	public void Slice_OfALargeArray_ShouldFitTheDefaultWorkLimit()
	{
		JsonNode? result = _engine.Parse("""{"slice":[{"var":"a"},0]}""").Evaluate(Numbers(100_000));

		Assert.Equal(100_000, result!.AsArray().Count);
	}

	[Theory]
	[InlineData("length", """{"length":5}""")]
	[InlineData("sort", """{"sort":5}""")]
	[InlineData("slice", """{"slice":[5,0]}""")]
	[InlineData("abs", """{"abs":{"var":"huge"}}""")]
	[InlineData("round", """{"round":[1,29]}""")]
	[InlineData("ceil", """{"ceil":{"var":"huge"}}""")]
	[InlineData("floor", """{"floor":{"var":"huge"}}""")]
	[InlineData("val", """{"val":[[1]]}""")]
	[InlineData("exists", """{"exists":[[1]]}""")]
	[InlineData("throw", """{"throw":"x"}""")]
	public void Failure_ShouldNameTheOperatorAndItsPlace(string name, string operation)
	{
		JsonLogicRule rule = _engine.Parse($$"""{"!":[{{operation}}]}""");

		JsonLogicException exception = Assert.Throws<JsonLogicException>(() => rule.Evaluate(JsonNode.Parse("""{"huge":1e300}""")));

		Assert.Equal(name, exception.Operator);
		Assert.Equal("/!/0", exception.Path);
	}

	[Theory]
	[InlineData("length")]
	[InlineData("sort")]
	[InlineData("slice")]
	[InlineData("abs")]
	[InlineData("round")]
	[InlineData("ceil")]
	[InlineData("floor")]
	public void DefaultEngine_ShouldNotKnowTheName(string name)
	{
		Assert.False(JsonLogicEngine.Default.IsOperator(name));
		Assert.True(_engine.IsOperator(name));
	}
}
