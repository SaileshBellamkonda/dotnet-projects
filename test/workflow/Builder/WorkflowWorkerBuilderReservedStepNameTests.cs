// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Engine;

namespace GoldBull.Workflow.Builder;

/// <summary>
/// Proves that no registration path accepts a step whose name starts with the prefix the global steps reserve.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Performance", "CA1859:Use concrete types when possible for improved performance", Justification = "The tests are about the interface that declares the members.")]
public sealed class WorkflowWorkerBuilderReservedStepNameTests
{
	private static readonly Func<IServiceProvider, StepDefinition> _unused = static _ => throw new NotSupportedException("The factory is never called: nothing here dispatches.");

	private interface IAnnotatedSteps
	{
		[Step(Name = "Hash", Version = "V1")]
		Task<string> HashAsync(string value);
	}

	private static IWorkflowWorkerBuilder NewBuilder() => new WorkflowWorkerBuilder(new ServiceCollection());

	[Theory]
	[InlineData("$global/x")]
	[InlineData("$global/Hash")]
	[InlineData("$GLOBAL/x")]
	public void AddStep_AReservedName_IsRefusedNamingIt(string name)
	{
		IWorkflowWorkerBuilder builder = NewBuilder();

		ArgumentException unowned = Assert.Throws<ArgumentException>(() => builder.AddStep(_unused, name, "V1"));
		ArgumentException owned = Assert.Throws<ArgumentException>(() => builder.AddStep(_unused, name, "V1", "Lab.Steps"));

		Assert.Contains($"'{name}'", unowned.Message, StringComparison.Ordinal);
		Assert.Contains($"'{name}'", owned.Message, StringComparison.Ordinal);
	}

	[Fact]
	public void AddAnnotatedSteps_UnderTheServiceKeyThatSpellsThePrefix_AreRefused()
	{
		IWorkflowWorkerBuilder builder = NewBuilder();

		ArgumentException exception = Assert.Throws<ArgumentException>(() => builder.AddAnnotatedStepsFromInterface<IAnnotatedSteps>("$global"));

		Assert.Contains("'$global/Hash'", exception.Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task TheWorkersOwnRegistrations_RefuseAReservedName()
	{
		WorkflowWorker worker = new(
			catalog => new WorkflowDispatcher("workflows", (_, _) => Task.FromResult<WorkflowWorkItem?>(null), _ => Task.CompletedTask, catalog),
			catalog => new StepDispatcher("steps", (_, _) => Task.FromResult<StepWorkItem?>(null), (_, _) => Task.CompletedTask, catalog));
		await using ConfiguredAsyncDisposable lifetime = worker.ConfigureAwait(true);
		InstanceFactory<StepDefinition> reserved = new("$global/x", "V1", static _ => throw new NotSupportedException());

		ArgumentException one = Assert.Throws<ArgumentException>(() => worker.AddStep(reserved));
		ArgumentException many = Assert.Throws<ArgumentException>(() => worker.AddSteps(reserved));

		Assert.Contains("'$global/x'", one.Message, StringComparison.Ordinal);
		Assert.Contains("'$global/x'", many.Message, StringComparison.Ordinal);
		Assert.Empty(worker.RegisteredStepNames);
	}

	[Theory]
	[InlineData("$global")]
	[InlineData("$globalx/Hash")]
	[InlineData("Lab/$global/x")]
	[InlineData("global/Hash")]
	public void AddStep_ANameThatOnlyResemblesThePrefix_IsRegistered(string name)
		=> Assert.Null(Record.Exception(() => NewBuilder().AddStep(_unused, name, "V1")));
}
