// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Proves what a started worker tells the worker registry about its steps and about the labels, descriptions and
/// schemas of its workflows, and that it names what the registry cannot keep.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class WorkflowWorkerCatalogueTests
{
	private const string TEXT_SCHEMA = """{"type":"string"}""";

	[Fact]
	public async Task AnnotatedSteps_ArePublishedWithWhatTheirMethodsSay_UnderTheNameTheyRunAs()
	{
		WorkflowWorkerRegistration registration = await RegisterAsync(builder => builder
			.AddAnnotatedStepsFromInterface<IPingSteps>()
			.AddAnnotatedStepsFromInterface<IPingSteps>("tenant")
			.AddStep(_ => new EchoStep(), "Raw", "V1")).ConfigureAwait(true);

		// A step nothing is known about, here the one registered as a plain definition, is not listed.
		Assert.Equal(
			["Cat/Ping@V1", "Cat/Ping@V2", "tenant/Cat/Ping@V1", "tenant/Cat/Ping@V2"],
			registration.Steps.Select(static step => $"{step.Name}@{step.Version}").Order(StringComparer.Ordinal));

		foreach (string name in (string[])["Cat/Ping", "tenant/Cat/Ping"])
		{
			WorkflowStepDescriptor step = Step(registration, name, "V1");
			Assert.Equal("Ping", step.Label);
			Assert.Equal("Answers.", step.Description);
			Assert.True(step.ConnectionsMarked);
			Assert.Contains("\"x-connection\":\"http\"", step.InputSchema, StringComparison.Ordinal);
			Assert.Contains("string", step.OutputSchema, StringComparison.Ordinal);
		}
	}

	[Fact]
	public async Task DescribedSteps_ArePublishedAsDescribed_InPlaceOfWhatWouldBeDerived()
	{
		WorkflowStepDescriptor annotated = new() { Name = "Cat/Ping", Version = "V1", Label = "Own", InputSchema = TEXT_SCHEMA };
		WorkflowStepDescriptor plain = new() { Name = "Raw", Version = "V1", OutputSchema = TEXT_SCHEMA, ConnectionsMarked = true };

		WorkflowWorkerRegistration registration = await RegisterAsync(builder => builder
			.DescribeStep(plain)
			.AddAnnotatedStepsFromInterface<IPingSteps>()
			.AddStep(_ => new EchoStep(), "Raw", "V1")
			.DescribeStep(annotated)).ConfigureAwait(true);

		Assert.Equal(annotated, Step(registration, "Cat/Ping", "V1"));
		Assert.Equal(plain, Step(registration, "Raw", "V1"));
		Assert.Equal(3, registration.Steps.Count);
	}

	// A package that registers its steps under its own name wraps the builder and passes each registration on.
	[Fact]
	public async Task StepsRegisteredThroughAWrappingBuilder_AreDescribedToo()
	{
		WorkflowWorkerRegistration registration = await RegisterAsync(
			builder => new ForwardingBuilder(builder).AddAnnotatedStepsFromInterface<IPingSteps>()).ConfigureAwait(true);

		Assert.Equal("Ping", Step(registration, "Cat/Ping", "V1").Label);
	}

	[Fact]
	public async Task WithASerializerOfItsOwn_AWorkerListsStepsAndWorkflowsWithoutDerivedSchemas()
	{
		WorkflowWorkerRegistration registration = await RegisterAsync(
			builder => builder.AddAnnotatedStepsFromInterface<IPingSteps>().AddAnnotatedWorkflowsFrom(typeof(LabelledWorkflow)),
			services => services.AddSingleton<IPayloadSerializer>(new RecordingPayloadSerializer())).ConfigureAwait(true);

		WorkflowStepDescriptor step = Step(registration, "Cat/Ping", "V1");
		Assert.Equal("Ping", step.Label);
		Assert.Null(step.InputSchema);
		Assert.Null(step.OutputSchema);
		Assert.False(step.ConnectionsMarked);

		WorkflowDefinitionDescriptor workflow = Assert.Single(registration.Definitions);
		Assert.Equal("Order", workflow.Label);
		Assert.Null(workflow.InputSchema);
		Assert.False(workflow.ConnectionsMarked);
	}

	// The registry is how a host learns that the relay is served, so a worker that registers it has to list it.
	[Fact]
	public async Task TheEventRelay_IsPublishedUnderItsReservedNameAndVersion()
	{
		WorkflowWorkerRegistration registration = await RegisterAsync(static builder => builder.AddEventRelayWorkflow()).ConfigureAwait(true);

		WorkflowDefinitionDescriptor relay = Assert.Single(registration.Definitions);
		Assert.Equal((WorkflowDefinitionKind.Workflow, "Workflow/EventRelay", "V1"), (relay.Kind, relay.Name, relay.Version));
	}

	[Fact]
	public async Task AnnotatedWorkflow_IsPublishedWithTheLabelAndDescriptionOfItsAttribute()
	{
		WorkflowWorkerRegistration registration = await RegisterAsync(
			builder => builder.AddAnnotatedWorkflowsFrom(typeof(LabelledWorkflow))).ConfigureAwait(true);

		WorkflowDefinitionDescriptor workflow = Assert.Single(registration.Definitions);
		Assert.Equal("Order", workflow.Label);
		Assert.Equal("Places an order.", workflow.Description);
		Assert.True(workflow.ConnectionsMarked);
		Assert.Contains("\"x-connection\":\"sql\"", workflow.InputSchema, StringComparison.Ordinal);

		// Workflow output schemas are only ever described.
		Assert.Null(workflow.OutputSchema);
	}

	[Fact]
	public async Task DescribedWorkflow_IsPublishedAsDescribed_AndKeepsFromTheAttributeWhatIsNotDescribed()
	{
		WorkflowWorkerRegistration registration = await RegisterAsync(builder => builder
			.AddAnnotatedWorkflowsFrom(typeof(LabelledWorkflow))
			.DescribeDefinition(new WorkflowDefinitionDescriptor
			{
				Kind = WorkflowDefinitionKind.Workflow,
				Name = "Labelled",
				Version = "V1",
				Label = "Other",
				InputSchema = TEXT_SCHEMA,
				OutputSchema = TEXT_SCHEMA,
			})).ConfigureAwait(true);

		Assert.Equal(
			new WorkflowDefinitionDescriptor
			{
				Kind = WorkflowDefinitionKind.Workflow,
				Name = "Labelled",
				Version = "V1",
				Label = "Other",
				Description = "Places an order.",
				InputSchema = TEXT_SCHEMA,
				OutputSchema = TEXT_SCHEMA,

				// As the description gives it, although the attribute states otherwise: the schema is the author's.
				ConnectionsMarked = false,
			},
			Assert.Single(registration.Definitions));
	}

	// A description that only labels a workflow, or gives its output, leaves what is derived from its input type. It
	// replaces the description before it whole, the schema of that one included.
	[Fact]
	public async Task DescribedWorkflow_WithoutAnInputSchema_KeepsTheDerivedOneAndItsMarks()
	{
		WorkflowWorkerRegistration registration = await RegisterAsync(builder => builder
			.AddAnnotatedWorkflowsFrom(typeof(LabelledWorkflow))
			.DescribeDefinition(new WorkflowDefinitionDescriptor { Kind = WorkflowDefinitionKind.Workflow, Name = "Labelled", Version = "V1", InputSchema = TEXT_SCHEMA })
			.DescribeDefinition(new WorkflowDefinitionDescriptor
			{
				Kind = WorkflowDefinitionKind.Workflow,
				Name = "Labelled",
				Version = "V1",
				Label = "Other",
				OutputSchema = TEXT_SCHEMA,
			})).ConfigureAwait(true);

		WorkflowDefinitionDescriptor workflow = Assert.Single(registration.Definitions);
		Assert.Equal("Other", workflow.Label);
		Assert.Equal(TEXT_SCHEMA, workflow.OutputSchema);
		Assert.Contains("\"x-connection\":\"sql\"", workflow.InputSchema, StringComparison.Ordinal);
		Assert.True(workflow.ConnectionsMarked);
	}

	[Fact]
	public async Task DescribedEntity_IsPublishedWithItsLabelDescriptionAndOutputSchema()
	{
		WorkflowDefinitionDescriptor described = new()
		{
			Kind = WorkflowDefinitionKind.Entity,
			Name = "Counter",
			Label = "Counter",
			Description = "Counts.",
			OutputSchema = TEXT_SCHEMA,
			ConnectionsMarked = true,
		};

		WorkflowWorkerRegistration registration = await RegisterAsync(
			builder => builder.AddEntity(_ => null!, "Counter").DescribeDefinition(described)).ConfigureAwait(true);

		Assert.Equal(described, Assert.Single(registration.Definitions));
	}

	[Fact]
	public void DescribingAStepThatIsNotRegistered_FailsWhenTheWorkerIsBuilt()
	{
		using ServiceProvider provider = Build(builder => builder
			.AddStep(_ => new EchoStep(), "Raw", "V1")
			.DescribeStep(new WorkflowStepDescriptor { Name = "Raw", Version = "V2" }));

		InvalidOperationException thrown = Assert.Throws<InvalidOperationException>(() => provider.GetRequiredService<WorkflowWorker>());
		Assert.Contains("'Raw'", thrown.Message, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(" ", "V1", null, null)]
	[InlineData("Raw", " ", null, null)]
	[InlineData("Raw", "V1", "[1]", null)]
	[InlineData("Raw", "V1", null, "not json")]
	public void DescribingAStepWithoutAnIdentityOrWithSomethingThatIsNoSchema_IsRefused(string name, string version, string? input, string? output)
	{
		WorkflowWorkerBuilder builder = new(new ServiceCollection());

		Assert.Throws<ArgumentException>(() => builder.DescribeStep(
			new WorkflowStepDescriptor { Name = name, Version = version, InputSchema = input, OutputSchema = output }));
	}

	[Fact]
	public void DescribingAnOutputThatIsNoSchema_IsRefused()
	{
		WorkflowWorkerBuilder builder = new(new ServiceCollection());

		Assert.Throws<ArgumentException>(() => builder.DescribeDefinition(
			new WorkflowDefinitionDescriptor { Kind = WorkflowDefinitionKind.Workflow, Name = "Order", OutputSchema = "[1]" }));
	}

	// Thirty-four schemas of 60 KiB fit in the 2 MiB the steps of one worker have, so the last twenty-six of sixty are
	// left out. The warning names twenty of what is left out and counts the rest.
	[Fact]
	public async Task WhatTheRegistryCannotKeep_IsNamed_AndTheRestCounted()
	{
		string schema = $$"""{"description":"{{new string('a', 60 * 1024)}}"}""";
		string longName = new('n', WorkflowWorkerRegistryLimits.MAX_NAME_LENGTH + 1);
		using WarningCollector warnings = new();

		WorkflowWorkerRegistration registration = await RegisterAsync(
			builder =>
			{
				builder.AddWorkflow(_ => null!, longName, "V1");
				for (int number = 0; number < 60; number++)
				{
					string name = string.Create(CultureInfo.InvariantCulture, $"Big/{number:00}");
					builder.AddStep(_ => new EchoStep(), name, "V1")
						.DescribeStep(new WorkflowStepDescriptor { Name = name, Version = "V1", InputSchema = schema });
				}
			},
			services => services.AddSingleton<ILoggerFactory>(warnings)).ConfigureAwait(true);

		Assert.Equal(60, registration.Steps.Count);
		Assert.Equal(34, registration.Steps.Count(static step => step.InputSchema is not null));

		string warning = Assert.Single(warnings.Messages);
		Assert.Contains($"workflow '{longName}' version 'V1'", warning, StringComparison.Ordinal);
		Assert.Contains("input schema of step 'Big/34' version 'V1'", warning, StringComparison.Ordinal);
		Assert.DoesNotContain("'Big/33'", warning, StringComparison.Ordinal);

		// The definition and the first nineteen schemas are named; seven more are not.
		Assert.Contains("'Big/52'", warning, StringComparison.Ordinal);
		Assert.DoesNotContain("'Big/53'", warning, StringComparison.Ordinal);
		Assert.Contains("and 7 more", warning, StringComparison.Ordinal);
	}

	private static WorkflowStepDescriptor Step(WorkflowWorkerRegistration registration, string name, string version)
		=> Assert.Single(registration.Steps, step => step.Name == name && step.Version == version);

	private static ServiceProvider Build(Action<IWorkflowWorkerBuilder> configure, Action<IServiceCollection>? services = null, IWorkflowStore? store = null)
	{
		ServiceCollection collection = new();
		collection.AddSingleton(store ?? new ScriptedWorkflowStore());
		services?.Invoke(collection);
		collection.AddWorkflowWorker(configure);
		return collection.BuildServiceProvider();
	}

	/// <summary>Starts a worker over a store that keeps the registry, and gives back what it registered.</summary>
	private static async Task<WorkflowWorkerRegistration> RegisterAsync(Action<IWorkflowWorkerBuilder> configure, Action<IServiceCollection>? services = null)
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		RegistryStore store = new();
		ServiceProvider provider = Build(configure, services, store);
		await using (provider.ConfigureAwait(false))
		{
			WorkflowWorker worker = provider.GetRequiredService<WorkflowWorker>();
			await worker.StartAsync(cancellationToken).ConfigureAwait(false);
			WorkflowWorkerRegistration registration = await store.Registration
				.WaitAsync(TimeSpan.FromSeconds(30), cancellationToken).ConfigureAwait(false);
			await worker.StopAsync(forced: true, cancellationToken).ConfigureAwait(false);
			return registration;
		}
	}
}
