// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Workflow.Steps.Transform;

/// <summary>Tests of <c>Transform/Map</c>. Expression results are those of the JMESPath specification (jmespath.org/specification.html).</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TransformMapTests
{
	private const string PEOPLE = """{"people":[{"name":"ann","age":41},{"name":"bob","age":17}]}""";

	[Theory]
	[InlineData("people[].name", """["ann","bob"]""")]
	[InlineData("people[?age > `18`].{who: name, years: age}", """[{"who":"ann","years":41}]""")]
	[InlineData("length(people)", "2")]
	public async Task Map_AnExpression_ReshapesTheInput(string expression, string expected)
	{
		using TransformStepsHost host = new();

		TransformMapResultV1 result = await host.MapAsync(PEOPLE, expression).ConfigureAwait(true);

		TransformStepsHost.AssertJson(expected, result.Value);
	}

	[Fact]
	public async Task Map_AnExpressionThatFindsNothing_GivesNull()
	{
		using TransformStepsHost host = new();

		TransformMapResultV1 result = await host.MapAsync(PEOPLE, "nobody").ConfigureAwait(true);

		Assert.Null(result.Value);
	}

	// The input stays the caller's: the result can be changed or serialised beside it.
	[Fact]
	public async Task Map_TheResult_IsDetachedFromTheInput()
	{
		using TransformStepsHost host = new();
		JsonNode input = JsonNode.Parse(PEOPLE)!;

		TransformMapResultV1 result = await host.Steps.MapV1Async(new TransformMapRequestV1(input, "people"), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Null(result.Value!.Parent);
		TransformStepsHost.AssertJson(PEOPLE, input);
	}

	[Theory]
	[InlineData("")]
	[InlineData("people[")]
	[InlineData("no_such_function(people)")]
	[InlineData("abs(people)")]
	public async Task Map_AnUnusableExpression_Fails(string expression)
	{
		using TransformStepsHost host = new();

		await Assert.ThrowsAsync<StepFailureException>(() => host.MapAsync(PEOPLE, expression)).ConfigureAwait(true);
	}

	// Each multiselect doubles the result, so the text is small and the output is not.
	[Fact]
	public async Task Map_AResultOverTheOutputLimit_Fails()
	{
		using TransformStepsHost host = new(static options => options.MaxOutputBytes = 1_000);
		string expression = string.Join(" | ", Enumerable.Repeat("[@, @]", 12));

		await Assert.ThrowsAsync<StepFailureException>(() => host.MapAsync(PEOPLE, expression)).ConfigureAwait(true);
	}

	// The engine's work limit (1,000,000 by default) stops this long before a result of 2^40 items exists.
	[Fact]
	public async Task Map_AnExpressionThatPassesTheWorkLimit_Fails()
	{
		using TransformStepsHost host = new();
		string expression = string.Join(" | ", Enumerable.Repeat("[@, @][]", 40));

		await Assert.ThrowsAsync<StepFailureException>(() => host.MapAsync("[1,2]", expression)).ConfigureAwait(true);
	}

	[Fact]
	public async Task Map_AnInputOverTheLimit_Fails()
	{
		using TransformStepsHost host = new(static options => options.MaxInputBytes = 20);

		await Assert.ThrowsAsync<StepFailureException>(() => host.MapAsync(PEOPLE, "length(people)")).ConfigureAwait(true);
	}
}
