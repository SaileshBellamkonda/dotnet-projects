// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <content>A scheduled name is text of the caller, so neither the span name nor an attribute of a step resolved by a prefix holds it.</content>
public sealed partial class EngineTracingTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Step_ResolvedByAPrefix_IsNamedAndTaggedByThePrefix()
	{
		using ActivitySource source = new("EngineTracingTests.StepPrefix");
		using SpanRecorder recorder = new(source);

		RegisteredInstanceCatalog<StepDefinition> catalog = new();
		catalog.AddPrefix(new InstanceFactory<StepDefinition>("RestPublished/", null, _ => new ScriptedStep((_, _) => Task.FromResult<string?>(null))));
		using StepDispatcher dispatcher = new("steps", (_, _) => Task.FromResult<StepWorkItem?>(null), (_, _) => Task.CompletedTask, catalog) { ActivitySource = source };

		await dispatcher.DispatchAsync(StepItem("RestPublished/crm/unmistakable", null), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Activity span = Assert.Single(recorder.Finished);
		Assert.Equal("step:RestPublished/", span.OperationName);
		Assert.Equal("step:RestPublished/", span.DisplayName);
		Assert.Equal("RestPublished/", span.GetTagItem(EngineMetrics.STEP_NAME_TAG));
		Assert.DoesNotContain(span.TagObjects, tag => tag.Value?.ToString()?.Contains("unmistakable", StringComparison.Ordinal) == true);
	}
}
