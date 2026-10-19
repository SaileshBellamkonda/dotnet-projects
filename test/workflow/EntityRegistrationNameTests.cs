// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Builder;
using GoldBull.Workflow.Engine;

namespace GoldBull.Workflow;

/// <summary>
/// Proves that an entity cannot be registered under a name that no entity id can hold: it would start and never be reachable.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class EntityRegistrationNameTests
{
	private const string MARKER_NAME = "marker.4711";

	private static readonly Func<IServiceProvider, EntityDefinition> _unused = static _ => throw new NotSupportedException("The factory is never called: nothing here dispatches.");

	/// <summary>Gets names outside the entity name rule.</summary>
	public static TheoryData<string> UnaddressableNames => ["Inventory.V2", "@counter", "a@b", "a b", "a/b", MARKER_NAME, new string('a', 253)];

	/// <summary>Gets names an entity can be registered and addressed under.</summary>
	public static TheoryData<string> AddressableNames => ["Inventory", "lab-entity", "a_b:c", "Zähler", new string('a', 252)];

	[Theory]
	[MemberData(nameof(UnaddressableNames))]
	public void TheBuilder_RefusesAnUnaddressableName(string name)
	{
		WorkflowWorkerBuilder builder = new(new ServiceCollection());

		ArgumentException refusal = Assert.Throws<ArgumentException>(() => builder.AddEntity(_unused, name));

		Assert.Equal("name", refusal.ParamName);
		Assert.DoesNotContain(MARKER_NAME, refusal.Message, StringComparison.Ordinal);
	}

	[Theory]
	[MemberData(nameof(UnaddressableNames))]
	public async Task TheWorker_RefusesAnUnaddressableName_OneAtATimeAndInABatch(string name)
	{
		WorkflowWorker worker = NewWorker();
		await using ConfiguredAsyncDisposable lifetime = worker.ConfigureAwait(true);
		InstanceFactory<EntityDefinition> entity = new(name, version: null, static _ => throw new NotSupportedException());

		ArgumentException one = Assert.Throws<ArgumentException>(() => worker.AddEntity(entity));
		ArgumentException many = Assert.Throws<ArgumentException>(() => worker.AddEntities(entity));

		Assert.Equal("entity", one.ParamName);
		Assert.Equal("registrations", many.ParamName);
	}

	[Theory]
	[MemberData(nameof(AddressableNames))]
	public async Task AnAddressableName_IsRegistered(string name)
	{
		WorkflowWorker worker = NewWorker();
		await using ConfiguredAsyncDisposable lifetime = worker.ConfigureAwait(true);

		Assert.Null(Record.Exception(() => new WorkflowWorkerBuilder(new ServiceCollection()).AddEntity(_unused, name)));
		Assert.Null(Record.Exception(() => worker.AddEntity(new InstanceFactory<EntityDefinition>(name, version: null, static _ => throw new NotSupportedException()))));
	}

	private static WorkflowWorker NewWorker() => new(
		catalog => new WorkflowDispatcher("workflows", (_, _) => Task.FromResult<WorkflowWorkItem?>(null), _ => Task.CompletedTask, catalog),
		catalog => new StepDispatcher("steps", (_, _) => Task.FromResult<StepWorkItem?>(null), (_, _) => Task.CompletedTask, catalog));
}
