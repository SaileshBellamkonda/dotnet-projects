// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <content>A scheduled name is text of the caller, so a step resolved by a prefix is measured under the prefix.</content>
public sealed partial class EngineMetricsTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ManyNamesUnderOnePrefix_ShareOneStepNameTag()
	{
		const string PREFIX = "orders/RestPublished/";
		using Meter meter = new("EngineMetricsTests.Prefix");
		using MeasurementRecorder recorder = new(meter);

		// Every second name fails, so that both endings are measured under the prefix.
		RegisteredInstanceCatalog<StepDefinition> catalog = new();
		catalog.AddPrefix(new InstanceFactory<StepDefinition>(PREFIX, null, _ => new ScriptedStep((context, _) => context.StepName?.EndsWith('1') == true
			? Task.FromException<string?>(new InvalidOperationException("step boom"))
			: Task.FromResult<string?>(null))));
		using StepDispatcher dispatcher = new("steps", (_, _) => Task.FromResult<StepWorkItem?>(null), (_, _) => Task.CompletedTask, catalog) { Meter = meter };

		for (int index = 0; index < 20; index++)
		{
			await dispatcher.DispatchAsync(PrefixedItem(PREFIX + "crm/op" + index.ToString(CultureInfo.InvariantCulture)), TestContext.Current.CancellationToken).ConfigureAwait(true);
		}

		Assert.Equal(20, recorder.Values("workflow.engine.step.count").Count);
		Assert.Equal(20, recorder.Values("workflow.engine.step.count", (EngineMetrics.STEP_NAME_TAG, PREFIX)).Count);
		Assert.Equal(20, recorder.Values("workflow.engine.step.duration", (EngineMetrics.STEP_NAME_TAG, PREFIX)).Count);
	}

	private static StepWorkItem PrefixedItem(string name) => new()
	{
		Id = "wi-1",
		LockedUntilUtc = DateTime.MaxValue,
		Message = new WorkflowMessage
		{
			Instance = _instance,
			Event = new StepScheduledRecord { EventId = 7, Name = name },
		},
	};
}
