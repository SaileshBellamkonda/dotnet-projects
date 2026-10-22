// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Json.Logic;

namespace GoldBull.ServiceNow.Workflow;

/// <summary>
/// Unit tests for the shape of the ticket-dedup step contract: names, versions, the engine conventions every step contract follows (a request, a trailing
/// <see cref="CancellationToken"/>, a task of a V1 result), that the contract can be registered with a worker and run through the engine's own method step, the DTO base types, and the
/// constants and enums that are part of the serialized contract.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TicketDedupStepContractTests
{
	private static IEnumerable<(MethodInfo Method, StepAttribute Attribute)> Steps()
		=> typeof(ITicketDedupSteps)
			.GetMethods()
			.Select(static method => (method, method.GetCustomAttribute<StepAttribute>()!));

	private static IEnumerable<Type> DedupDtos()
		=> typeof(ITicketDedupSteps).Assembly.GetExportedTypes()
			.Where(static type => type.Name.StartsWith("Ticket", StringComparison.Ordinal) && type.Name.EndsWith("V1", StringComparison.Ordinal));

	#region Step names

	/// <summary>
	/// Verifies the exact set of step names and versions, and that they are the ones the constants give.
	/// </summary>
	[Fact]
	public void Steps_HaveExpectedNamesAndVersions()
	{
		// Act
		string[] names = [.. Steps().Select(static s => $"{s.Attribute.Name}@{s.Attribute.Version}").Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(["ITSM/Ticket/FindDuplicates@V1", "ITSM/Ticket/ResolveDuplicates@V1"], names);
		Assert.Equal(
			[
				$"{ServiceNowWorkflowConstants.STEP_TICKET_FIND_DUPLICATES_NAME}@{ServiceNowWorkflowConstants.STEP_TICKET_FIND_DUPLICATES_VERSION}",
				$"{ServiceNowWorkflowConstants.STEP_TICKET_RESOLVE_DUPLICATES_NAME}@{ServiceNowWorkflowConstants.STEP_TICKET_RESOLVE_DUPLICATES_VERSION}",
			],
			names);
	}

	/// <summary>
	/// Verifies the method names that pair with each step name.
	/// </summary>
	[Fact]
	public void Steps_HaveExpectedMethodNames()
	{
		// Act
		string[] methods = [.. Steps().Select(static s => s.Method.Name).Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(["FindDuplicatesV1Async", "ResolveDuplicatesV1Async"], methods);
	}

	/// <summary>
	/// Verifies that each name goes with its own method, not just that the two sets of names agree.
	/// </summary>
	[Fact]
	public void Steps_PairEachNameWithItsOwnMethod()
	{
		// Act
		Dictionary<string, string> byMethod = Steps().ToDictionary(static s => s.Method.Name, static s => s.Attribute.Name, StringComparer.Ordinal);

		// Assert
		Assert.Equal(ServiceNowWorkflowConstants.STEP_TICKET_FIND_DUPLICATES_NAME, byMethod[nameof(ITicketDedupSteps.FindDuplicatesV1Async)]);
		Assert.Equal(ServiceNowWorkflowConstants.STEP_TICKET_RESOLVE_DUPLICATES_NAME, byMethod[nameof(ITicketDedupSteps.ResolveDuplicatesV1Async)]);
	}

	/// <summary>
	/// Verifies the workflow name and version, and that they follow the same <c>Feature/Area/Operation</c> pattern as the steps.
	/// </summary>
	[Fact]
	public void WorkflowName_AndVersion_AreTheExpectedOnes()
	{
		// Assert
		Assert.Equal("ITSM/Ticket/Dedup", ServiceNowWorkflowConstants.WORKFLOW_TICKET_DEDUP_NAME);
		Assert.Equal("V1", ServiceNowWorkflowConstants.WORKFLOW_TICKET_DEDUP_VERSION);
		Assert.All(
			new[]
			{
				ServiceNowWorkflowConstants.WORKFLOW_TICKET_DEDUP_NAME,
				ServiceNowWorkflowConstants.STEP_TICKET_FIND_DUPLICATES_NAME,
				ServiceNowWorkflowConstants.STEP_TICKET_RESOLVE_DUPLICATES_NAME,
			},
			static name => Assert.Equal(3, name.Split('/').Length));
	}

	#endregion

	#region Conventions

	/// <summary>
	/// Verifies that every step method has a single request parameter plus a trailing <see cref="CancellationToken"/> that defaults to none, and returns a task of a V1 result.
	/// </summary>
	/// <remarks>
	/// The <see cref="CancellationToken"/> parameter is new relative to V1's DTFx activities, which took the request alone: <see cref="MethodStep"/> injects the engine's own
	/// abort/lease-loss token into any parameter of that type rather than reading one from the scheduled input.
	/// </remarks>
	[Fact]
	public void Steps_FollowEngineConventions()
	{
		foreach ((MethodInfo method, _) in Steps())
		{
			// Act
			ParameterInfo[] parameters = method.GetParameters();
			Type returnType = method.ReturnType;

			// Assert
			Assert.Equal(2, parameters.Length);
			ParameterInfo request = Assert.Single(parameters, static p => p.ParameterType != typeof(CancellationToken));
			ParameterInfo token = Assert.Single(parameters, static p => p.ParameterType == typeof(CancellationToken));
			Assert.EndsWith("RequestV1", request.ParameterType.Name, StringComparison.Ordinal);
			Assert.Equal(0, request.Position);
			Assert.Equal(1, token.Position);
			Assert.Equal("cancellationToken", token.Name);
			Assert.True(token.HasDefaultValue, $"{method.Name}'s cancellationToken parameter must default to CancellationToken.None.");
			Assert.True(returnType.IsGenericType && returnType.GetGenericTypeDefinition() == typeof(Task<>), $"{method.Name} must return Task<T>.");
			Assert.EndsWith("ResultV1", returnType.GetGenericArguments()[0].Name, StringComparison.Ordinal);
			Assert.EndsWith("V1Async", method.Name, StringComparison.Ordinal);
			Assert.False(method.IsGenericMethod, $"{method.Name} must not be generic.");
		}
	}

	/// <summary>
	/// Verifies the request and result type of each step, so a rename or a swap of the DTOs fails here and not in a worker.
	/// </summary>
	[Fact]
	public void Steps_HaveTheExpectedRequestAndResultTypes()
	{
		// Act
		MethodInfo find = typeof(ITicketDedupSteps).GetMethod(nameof(ITicketDedupSteps.FindDuplicatesV1Async))!;
		MethodInfo resolve = typeof(ITicketDedupSteps).GetMethod(nameof(ITicketDedupSteps.ResolveDuplicatesV1Async))!;

		// Assert
		Assert.Equal(typeof(TicketDuplicateFindRequestV1), find.GetParameters()[0].ParameterType);
		Assert.Equal(typeof(Task<TicketDuplicateFindResultV1>), find.ReturnType);
		Assert.Equal(typeof(TicketDuplicateResolveRequestV1), resolve.GetParameters()[0].ParameterType);
		Assert.Equal(typeof(Task<TicketDuplicateResolveResultV1>), resolve.ReturnType);
	}

	/// <summary>
	/// Verifies that the request and result DTOs of the steps, and the workflow input and result, derive from the engine's base types and are not sealed.
	/// </summary>
	[Fact]
	public void RequestInputAndResultDtos_DeriveFromBaseTypes_AndAreNotSealed()
	{
		// Act
		Type[] dtos = [.. DedupDtos().Where(static type => type.Name.EndsWith("RequestV1", StringComparison.Ordinal) || type.Name.EndsWith("InputV1", StringComparison.Ordinal) || type.Name.EndsWith("ResultV1", StringComparison.Ordinal))];

		// Assert
		Assert.Equal(
			[
				"TicketDedupInputV1",
				"TicketDedupResultV1",
				"TicketDuplicateFindRequestV1",
				"TicketDuplicateFindResultV1",
				"TicketDuplicateResolveRequestV1",
				"TicketDuplicateResolveResultV1",
			],
			dtos.Select(static type => type.Name).Order(StringComparer.Ordinal));
		Assert.All(dtos, static type =>
		{
			bool isInput = type.Name.EndsWith("RequestV1", StringComparison.Ordinal) || type.Name.EndsWith("InputV1", StringComparison.Ordinal);
			Assert.True(isInput ? type.IsSubclassOf(typeof(BaseInput)) : type.IsSubclassOf(typeof(BaseResult)), $"{type.Name} must derive from the matching engine base type.");
		});
	}

	/// <summary>
	/// Verifies that no V1 DTO is sealed: a released contract may need a subtype, and the NetTiller DTOs follow the same rule. The in-process query type is not a V1 DTO and may be sealed.
	/// </summary>
	[Fact]
	public void V1Dtos_AreNotSealed()
	{
		// Act
		Type[] dtos = [.. DedupDtos().Where(static type => type.IsClass)];

		// Assert
		Assert.NotEmpty(dtos);
		Assert.All(dtos, static type => Assert.False(type.IsSealed, $"{type.Name} must be non-sealed like every V1 DTO."));
		Assert.True(typeof(TicketQuery).IsSealed);
	}

	/// <summary>
	/// Verifies that the workflow input is the only type named like a workflow input, and that it is not named like a step request.
	/// </summary>
	[Fact]
	public void WorkflowInputs_AreNamedInputNotRequest()
	{
		// Act
		string[] inputs = [.. typeof(ITicketDedupSteps).Assembly.GetExportedTypes()
			.Where(static type => type.Name.StartsWith("Ticket", StringComparison.Ordinal) && type.Name.EndsWith("InputV1", StringComparison.Ordinal))
			.Select(static type => type.Name)];

		// Assert
		Assert.Equal(["TicketDedupInputV1"], inputs);
	}

	#endregion

	#region Registration and the method step

	/// <summary>
	/// Verifies that the contract registers with a worker through <c>AddAnnotatedStepsFromInterface</c>, one step per method under the name and version of its attribute, and that each step resolves
	/// the implementation from the container and is run by the engine's <see cref="MethodStep"/>.
	/// </summary>
	[Fact]
	public async Task AddAnnotatedStepsFromInterface_RegistersBothStepsUnderTheirAttributeNames()
	{
		// Arrange
		ServiceCollection services = new();
		FakeTicketDedupSteps fake = new();
		services.AddSingleton<ITicketDedupSteps>(fake);
		await using ServiceProvider provider = services.BuildServiceProvider();
		StepRecorder recorder = new(services);

		// Act
		recorder.AddAnnotatedStepsFromInterface<ITicketDedupSteps>();

		// Assert
		Assert.Equal(
			[
				(ServiceNowWorkflowConstants.STEP_TICKET_FIND_DUPLICATES_NAME, ServiceNowWorkflowConstants.STEP_TICKET_FIND_DUPLICATES_VERSION),
				(ServiceNowWorkflowConstants.STEP_TICKET_RESOLVE_DUPLICATES_NAME, ServiceNowWorkflowConstants.STEP_TICKET_RESOLVE_DUPLICATES_VERSION),
			],
			recorder.Steps.Keys.Order());
		Assert.All(recorder.Steps.Values, factory => Assert.IsType<MethodStep>(factory(provider)));
	}

	/// <summary>
	/// Verifies that registering the contract under a service key prefixes each step name with the key and resolves the implementation by that key, which is how a host runs several ServiceNow instances side by side.
	/// </summary>
	[Fact]
	public async Task AddAnnotatedStepsFromInterface_WithAServiceKey_PrefixesTheNamesAndResolvesTheKeyedImplementation()
	{
		// Arrange
		ServiceCollection services = new();
		services.AddKeyedSingleton<ITicketDedupSteps>("prod-snow", new FakeTicketDedupSteps());
		await using ServiceProvider provider = services.BuildServiceProvider();
		StepRecorder recorder = new(services);

		// Act
		recorder.AddAnnotatedStepsFromInterface<ITicketDedupSteps>("prod-snow");

		// Assert
		Assert.Equal(
			[
				("prod-snow/ITSM/Ticket/FindDuplicates", "V1"),
				("prod-snow/ITSM/Ticket/ResolveDuplicates", "V1"),
			],
			recorder.Steps.Keys.Order());
		Assert.All(recorder.Steps.Values, factory => Assert.IsType<MethodStep>(factory(provider)));
	}

	/// <summary>
	/// Verifies, through the engine's method step, that the find step reads the request from the first element of the scheduled input array, hands the product the engine's own token (the
	/// token of the step run, not one from the input), and writes its result in the wire format.
	/// </summary>
	[Fact]
	public async Task FindStep_RunThroughTheMethodStep_PassesTheRunTokenAndReturnsTheResult()
	{
		// Arrange
		using CancellationTokenSource source = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		JsonPayloadSerializer serializer = new();
		FakeTicketDedupSteps fake = new();
		fake.Add("g1", TicketTestData.Row("A", "disk full"), TicketTestData.Row("B", "disk full"));
		MethodStep step = new(fake, typeof(ITicketDedupSteps).GetMethod(nameof(ITicketDedupSteps.FindDuplicatesV1Async))!);
		string input = $"[{serializer.Serialize(TicketTestData.Find(TicketTestData.EQUAL_TITLES_RULE))}]";

		// Act
		string? output = await step.Run(new StepRunContext { Instance = new WorkflowInstanceId { InstanceId = "i-1" }, CancellationToken = source.Token }, input);

		// Assert
		TicketDuplicateFindResultV1 result = (TicketDuplicateFindResultV1)serializer.Deserialize(output, typeof(TicketDuplicateFindResultV1))!;
		Assert.Equal(["g1:A>g1:B"], TicketTestData.Flatten(result));
		Assert.Equal(source.Token, Assert.Single(fake.QueryTokens));
	}

	/// <summary>
	/// Verifies, through the engine's method step, that the resolve step hands the product the engine's own token and returns the outcomes in the wire format.
	/// </summary>
	[Fact]
	public async Task ResolveStep_RunThroughTheMethodStep_PassesTheRunTokenAndReturnsTheOutcomes()
	{
		// Arrange
		using CancellationTokenSource source = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		JsonPayloadSerializer serializer = new();
		FakeTicketDedupSteps fake = new();
		MethodStep step = new(fake, typeof(ITicketDedupSteps).GetMethod(nameof(ITicketDedupSteps.ResolveDuplicatesV1Async))!);
		TicketDuplicateResolveRequestV1 request = new(
			"incident",
			[new TicketDuplicateResolveItemV1(TicketTestData.Record("g2", "INC2"), TicketTestData.Record("g1", "INC1"))],
			new TicketResolutionV1(new Dictionary<string, string> { ["state"] = "7" }));
		string input = $"[{serializer.Serialize(request)}]";

		// Act
		string? output = await step.Run(new StepRunContext { Instance = new WorkflowInstanceId { InstanceId = "i-1" }, CancellationToken = source.Token }, input);

		// Assert
		TicketDuplicateResolveResultV1 result = (TicketDuplicateResolveResultV1)serializer.Deserialize(output, typeof(TicketDuplicateResolveResultV1))!;
		TicketResolveOutcomeV1 outcome = Assert.Single(result.Outcomes);
		Assert.Equal(("INC2", "g2", "INC1", TicketResolveStatus.Resolved), (outcome.Id, outcome.Group, outcome.PrimaryId, outcome.Status));
		Assert.Equal(source.Token, Assert.Single(fake.ResolveTokens));
	}

	/// <summary>
	/// Verifies, through the engine's method step, that a token the run cancelled before it started stops the find step before the product is queried, with the cancellation the engine's own
	/// token carries.
	/// </summary>
	[Fact]
	public async Task FindStep_RunThroughTheMethodStep_WithACancelledRunToken_StopsBeforeQuerying()
	{
		// Arrange
		using CancellationTokenSource source = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		await source.CancelAsync();
		JsonPayloadSerializer serializer = new();
		FakeTicketDedupSteps fake = new();
		MethodStep step = new(fake, typeof(ITicketDedupSteps).GetMethod(nameof(ITicketDedupSteps.FindDuplicatesV1Async))!);
		string input = $"[{serializer.Serialize(TicketTestData.Find(TicketTestData.EQUAL_TITLES_RULE))}]";

		// Act
		OperationCanceledException exception = await Assert.ThrowsAnyAsync<OperationCanceledException>(
			() => step.Run(new StepRunContext { Instance = new WorkflowInstanceId { InstanceId = "i-1" }, CancellationToken = source.Token }, input));

		// Assert
		Assert.Equal(source.Token, exception.CancellationToken);
		Assert.Empty(fake.Queries);
	}

	private sealed class StepRecorder(IServiceCollection services) : IWorkflowWorkerBuilder
	{
		public Dictionary<(string Name, string Version), Func<IServiceProvider, StepDefinition>> Steps { get; } = [];

		public IServiceCollection Services { get; } = services;

		public IWorkflowWorkerBuilder AddWorkflow(Func<IServiceProvider, WorkflowDefinition> factory, string name, string version) => this;

		public IWorkflowWorkerBuilder AddStep(Func<IServiceProvider, StepDefinition> factory, string name, string version)
		{
			Steps[(name, version)] = factory;
			return this;
		}

		public IWorkflowWorkerBuilder AddEntity(Func<IServiceProvider, EntityDefinition> factory, string name) => this;

		public IWorkflowWorkerBuilder AddWorkflowDispatcherMiddleware(Func<DispatchContext, Func<Task>, Task> middleware) => this;

		public IWorkflowWorkerBuilder AddStepDispatcherMiddleware(Func<DispatchContext, Func<Task>, Task> middleware) => this;

		public IWorkflowWorkerBuilder AddEntityDispatcherMiddleware(Func<DispatchContext, Func<Task>, Task> middleware) => this;
	}

	#endregion

	#region Enums and constants

	/// <summary>
	/// Verifies that the line match mode of the contract has the same members, with the same values, in the same order as the mode of the JSON Logic library it is mapped to, so a
	/// conversion by value or by name is safe and a member added on one side fails here.
	/// </summary>
	[Fact]
	public void TicketLineMatchMode_MirrorsTheJsonLogicTextLineMatchMode()
	{
		// Act
		(string Name, int Value)[] contract = [.. Enum.GetValues<TicketLineMatchMode>().Select(static mode => (mode.ToString(), (int)mode))];
		(string Name, int Value)[] logic = [.. Enum.GetValues<TextLineMatchMode>().Select(static mode => (mode.ToString(), (int)mode))];

		// Assert
		Assert.Equal(logic, contract);
		Assert.Equal(5, contract.Length);
	}

	/// <summary>
	/// Verifies the members and values of the text op and resolve status enums, which are part of the serialized contract.
	/// </summary>
	[Fact]
	public void TextOp_AndResolveStatus_HaveTheExpectedMembersAndValues()
	{
		// Act
		(string Name, int Value)[] ops = [.. Enum.GetValues<TicketTextOp>().Select(static op => (op.ToString(), (int)op))];
		(string Name, int Value)[] statuses = [.. Enum.GetValues<TicketResolveStatus>().Select(static status => (status.ToString(), (int)status))];

		// Assert
		Assert.Equal([("ExcludeLines", 0), ("IncludeLines", 1), ("Extract", 2), ("ExtractAll", 3), ("Replace", 4), ("Normalize", 5)], ops);
		Assert.Equal([("Resolved", 0), ("NotFound", 1), ("Failed", 2), ("Skipped", 3)], statuses);
	}

	/// <summary>
	/// Verifies that the limits are consistent with each other: a default never exceeds its maximum, the totals can hold the per-group maximum, and the text-rule ceiling is the lower one.
	/// </summary>
	[Fact]
	public void Limits_AreConsistent()
	{
		// Assert
		Assert.InRange(ServiceNowWorkflowConstants.DEFAULT_MAX_TICKETS_PER_GROUP, 1, ServiceNowWorkflowConstants.MAX_TICKETS_PER_GROUP);
		Assert.True(ServiceNowWorkflowConstants.MAX_TICKETS_PER_GROUP <= ServiceNowWorkflowConstants.MAX_TOTAL_TICKETS);
		Assert.InRange(ServiceNowWorkflowConstants.DEFAULT_RESOLVE_BATCH_SIZE, 1, ServiceNowWorkflowConstants.MAX_RESOLVE_BATCH_SIZE);
		Assert.True(ServiceNowWorkflowConstants.MAX_COMPARISONS_TEXT_RULES < ServiceNowWorkflowConstants.MAX_COMPARISONS);
		Assert.True(ServiceNowWorkflowConstants.MAX_ASSIGNMENT_GROUPS >= 2);
		Assert.True(ServiceNowWorkflowConstants.MAX_DERIVED_FIELDS >= 1 && ServiceNowWorkflowConstants.MAX_STEPS_PER_DERIVED_FIELD >= 1);
		Assert.True(ServiceNowWorkflowConstants.MAX_TIMER_DAYS > 0 && ServiceNowWorkflowConstants.MAX_ERROR_LENGTH > 0 && ServiceNowWorkflowConstants.MAX_FIELDS > 0 && ServiceNowWorkflowConstants.MAX_RULE_LENGTH > 0 && ServiceNowWorkflowConstants.MAX_RESOLUTION_FIELDS > 0);
	}

	/// <summary>
	/// Verifies that the error codes and rule-data keys are distinct and non-empty, so a code or a key can be told apart and used in a message or a lookup.
	/// </summary>
	[Fact]
	public void ErrorCodes_AndRuleDataKeys_AreDistinct()
	{
		// Arrange
		string[] codes = [ServiceNowWorkflowConstants.ERROR_INVALID_INPUT, ServiceNowWorkflowConstants.ERROR_FIND_FAILED, ServiceNowWorkflowConstants.ERROR_FIND_TRUNCATED, ServiceNowWorkflowConstants.ERROR_RESOLVE_FAILED];
		string[] keys =
		[
			ServiceNowWorkflowConstants.RULE_DATA_PRIMARY,
			ServiceNowWorkflowConstants.RULE_DATA_CANDIDATE,
			ServiceNowWorkflowConstants.RULE_DATA_PRIMARY_GROUP,
			ServiceNowWorkflowConstants.RULE_DATA_CANDIDATE_GROUP,
			ServiceNowWorkflowConstants.RULE_DATA_DERIVED,
		];

		// Assert
		Assert.Equal(codes.Length, codes.Distinct(StringComparer.Ordinal).Count());
		Assert.Equal(keys.Length, keys.Distinct(StringComparer.Ordinal).Count());
		Assert.All(codes.Concat(keys), static value => Assert.False(string.IsNullOrWhiteSpace(value)));
	}

	#endregion
}
