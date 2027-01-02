// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// Pins the store SPI's shape.
/// </summary>
/// <remarks>
/// A contract of interfaces and records has no behaviour to exercise, so what is worth testing is the two claims
/// the slice actually makes. First, that the operation set is pinned member for member, so a drop or a silent
/// addition fails here rather than surfacing in <c>Workflow.Store.PostgreSQL</c>. Second,
/// that the payload boundary holds: the SPI hands a provider opaque envelopes for anything the store only
/// persists, and live model types only for what it must interpret.
/// </remarks>
public sealed class WorkflowStoreContractTests
{
	/// <summary>
	/// Every operation the store contract exposes, and nothing else.
	/// </summary>
	/// <remarks>
	/// Written out rather than reflected off the interfaces, so a test never agrees with whatever the contract
	/// happens to expose.
	/// </remarks>
	private static readonly string[] _expectedStoreOperations =
	[
		// Lifecycle
		"CreateIfNotExistsAsync", "DeleteAsync", "StartAsync", "StopAsync",

		// State
		"GetWorkflowStateAsync", "GetAllExecutionStatesAsync", "GetHistoryEventsAsync", "QueryAsync",
		"PurgeInstancesAsync",

		// An aggregate over the query filter, added because the count must honour exactly the predicates
		// the query does. Listed here deliberately -- this gate exists so a new store operation is a decision
		// rather than an accident, since every provider owes whatever appears in this set.
		"CountAsync",

		// Transport
		"TryClaimWorkflowAsync", "RenewWorkflowLockAsync", "AbandonWorkflowAsync", "ReleaseWorkflowAsync",
		"TryClaimStepAsync", "RenewStepLockAsync", "AbandonStepAsync", "SendMessagesAsync",

		// The three atomic operations that span both halves
		"CheckpointWorkflowAsync", "CompleteStepAsync", "CreateWorkflowAsync",
	];

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void IWorkflowStore_ExposesExactlyThePhase1OperationSet()
	{
		string[] actual = [.. typeof(IWorkflowStore).GetMethods()
			.Concat(typeof(IWorkflowStore).GetInterfaces().SelectMany(face => face.GetMethods()))
			.Where(method => !method.IsSpecialName)
			.Select(method => method.Name)
			.Distinct()
			.OrderBy(name => name, StringComparer.Ordinal)];

		Assert.Equal([.. _expectedStoreOperations.OrderBy(name => name, StringComparer.Ordinal)], actual);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void IWorkflowStore_ComposesTheStateTransportAndLifecycleFaces()
	{
		// The state/transport split survives the contract's move into the workflow abstractions project: a provider
		// composed of two systems implements the halves separately and bridges them with a transactional outbox.
		Assert.Contains(typeof(IWorkflowStateStore), typeof(IWorkflowStore).GetInterfaces());
		Assert.Contains(typeof(IWorkflowMessageTransport), typeof(IWorkflowStore).GetInterfaces());
		Assert.Contains(typeof(IWorkflowStoreLifecycle), typeof(IWorkflowStore).GetInterfaces());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void MaintenanceAndSignalAndEntityFaces_AreSeparateFromTheCoreContract()
	{
		// Deliberately not on IWorkflowStore: most providers need none of them, and a store should not implement
		// an empty method to say so. Correctness must never depend on the signal one in particular.
		Type[] core = typeof(IWorkflowStore).GetInterfaces();

		Assert.DoesNotContain(typeof(IWorkflowStoreMaintenance), core);
		Assert.DoesNotContain(typeof(IWorkAvailableSignal), core);
		Assert.DoesNotContain(typeof(IWorkflowEntityStore), core);
		Assert.DoesNotContain(typeof(IWorkflowApprovalStore), core);
		Assert.DoesNotContain(typeof(IWorkflowChangeFeed), core);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void EveryAsyncOperation_TakesAnOptionalCancellationTokenLast()
	{
		List<string> offenders = [];
		foreach (MethodInfo method in AllStoreInterfaces().SelectMany(face => face.GetMethods()).Where(m => !m.IsSpecialName))
		{
			ParameterInfo[] parameters = method.GetParameters();
			ParameterInfo? last = parameters.LastOrDefault();
			if (last?.ParameterType != typeof(CancellationToken) || !last.IsOptional)
			{
				offenders.Add($"{method.DeclaringType!.Name}.{method.Name}");
			}
		}

		Assert.Empty(offenders);
	}

	/// <summary>
	/// The payload boundary, made executable: no member anywhere in the SPI hands a provider a live history
	/// event or message object.
	/// </summary>
	/// <remarks>
	/// This is the rule that keeps a provider independent of the engine's serializer, and it is easy to erode one
	/// convenient property at a time. <see cref="WorkflowSnapshot"/> and <see cref="WorkflowStatus"/> are the
	/// deliberate exceptions — a store reads inside those, indexing and filtering on them — so they are named
	/// here as allowed rather than the rule being weakened to accommodate them.
	/// </remarks>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void NoStoreType_ExposesLiveEventOrMessageObjects()
	{
		Type[] forbidden = [typeof(History.WorkflowEvent), typeof(WorkflowMessage)];

		List<string> offenders = [];
		foreach (Type type in typeof(IWorkflowStore).Assembly.GetTypes()
			.Where(type => type.IsPublic && type.Namespace == typeof(IWorkflowStore).Namespace))
		{
			foreach (PropertyInfo property in type.GetProperties())
			{
				if (MentionsAny(property.PropertyType, forbidden))
				{
					offenders.Add($"{type.Name}.{property.Name}");
				}
			}

			foreach (MethodInfo method in type.GetMethods().Where(m => !m.IsSpecialName))
			{
				if (MentionsAny(method.ReturnType, forbidden) || method.GetParameters().Any(p => MentionsAny(p.ParameterType, forbidden)))
				{
					offenders.Add($"{type.Name}.{method.Name}");
				}
			}
		}

		Assert.Empty(offenders);
	}

	/// <summary>
	/// <see cref="WorkflowSnapshot"/> must carry every column a provider persists for an execution.
	/// </summary>
	/// <remarks>
	/// This exists because the field set silently shrank once. The snapshot is the one live model type the store
	/// reads inside, so a field missing here is a column that quietly stops being written — with no compile error
	/// anywhere, and invisible to the wire-format golden tests, whose goldens do not exercise the fields in question.
	/// Pinned as an explicit list so a removal has to be a deliberate edit to this test.
	/// </remarks>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void WorkflowSnapshot_CarriesEveryFieldAProviderPersists()
	{
		string[] expected =
		[
			"Instance", "Parent", "Name", "Version", "Tags", "Status", "CustomStatus", "CreatedTime",
			"ScheduledStartTime", "Generation", "LastUpdatedTime", "CompletedTime", "Input", "Output",
			"FailureDetails", "PendingEvents", "CompressedSize", "Size", "IsHidden", "FairnessKey",
		];

		string[] actual = [.. typeof(WorkflowSnapshot).GetProperties().Select(property => property.Name)];

		Assert.Equal(
			[.. expected.OrderBy(name => name, StringComparer.Ordinal)],
			[.. actual.OrderBy(name => name, StringComparer.Ordinal)]);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void WorkflowSnapshot_ScheduledStartTimeAndGeneration_DefaultToNullSoTheyStayOffTheWire()
	{
		// Both are additions, and both must be omitted when unset or the wire-format goldens gain fields the
		// package never wrote. Nullable rather than defaulted is what makes that true.
		WorkflowSnapshot snapshot = new()
		{
			Instance = new WorkflowInstanceId { InstanceId = "i-1" },
			Name = "Something",
			Status = WorkflowStatus.Running,
		};

		Assert.Null(snapshot.ScheduledStartTime);
		Assert.Null(snapshot.Generation);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void EveryStoreException_DerivesFromTheOneBase()
	{
		Type[] storeExceptions = [.. typeof(WorkflowStoreException).Assembly.GetTypes()
			.Where(type => type.IsPublic && typeof(Exception).IsAssignableFrom(type)
				&& type.Namespace == typeof(WorkflowStoreException).Namespace)];

		// Guards the guard: an empty set would make the assertion below vacuously true.
		Assert.Equal(15, storeExceptions.Length);
		Assert.All(storeExceptions, type => Assert.True(typeof(WorkflowStoreException).IsAssignableFrom(type)));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RetryabilityIsCarriedByType_NotByTheProviderErrorCode()
	{
		// A caller may retry a transient failure and must not retry a plain one. Nothing above the SPI should
		// ever have to parse ProviderErrorCode, which is provider-specific by definition.
		Assert.True(typeof(WorkflowStoreException).IsAssignableFrom(typeof(TransientWorkflowStoreException)));
		Assert.False(typeof(TransientWorkflowStoreException).IsAssignableFrom(typeof(LeaseLostException)));
		Assert.False(typeof(TransientWorkflowStoreException).IsAssignableFrom(typeof(WorkflowInstanceAlreadyExistsException)));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void WorkflowStoreException_PreservesTheProviderErrorCodeAndInnerException()
	{
		InvalidOperationException inner = new("driver blew up");
		WorkflowStoreException exception = new("could not checkpoint", "23505", inner);

		Assert.Equal("could not checkpoint", exception.Message);
		Assert.Equal("23505", exception.ProviderErrorCode);
		Assert.Same(inner, exception.InnerException);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void WorkflowQuery_DefaultsToNoFiltersAndOnePageOfCurrentExecutions()
	{
		WorkflowQuery query = new();

		Assert.Equal(100, query.PageSize);
		Assert.Null(query.RuntimeStatus);
		Assert.Null(query.ContinuationToken);
		Assert.False(query.ExcludeEntities);
		Assert.False(query.FetchInputsAndOutputs);

		// The default is the monitoring view — the current execution only, not the whole continue-as-new chain.
		Assert.False(query.IncludePreviousExecutions);
		Assert.False(query.IncludeHidden);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void HiddenFlags_DefaultToVisibleOnEveryRecordThatCarriesOne()
	{
		CreateWorkflowRequest create = new()
		{
			InstanceId = "i",
			ExecutionId = "e",
			ExecutionCreatedAt = DateTime.UtcNow,
			Name = "N",
			Version = "1.0",
			StartMessagePayload = "start",
			DedupeStatuses = [],
		};
		WorkflowInstanceBootstrap bootstrap = new() { ExecutionId = "e", ExecutionCreatedAt = DateTime.UtcNow, Name = "N", Version = "1.0" };
		WorkflowSnapshot snapshot = new() { Instance = new WorkflowInstanceId { InstanceId = "i", ExecutionId = "e" }, Name = "N", Status = WorkflowStatus.Running };
		WorkflowTrendQuery trend = new() { TimeFrom = DateTime.UtcNow, TimeTo = DateTime.UtcNow, Bucket = TimeSpan.FromHours(1) };

		Assert.False(create.IsHidden);
		Assert.False(bootstrap.IsHidden);
		Assert.False(snapshot.IsHidden);
		Assert.False(trend.IncludeHidden);
		Assert.False(new Engine.StartWorkflowOptions().IsHidden);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void WorkflowInstanceBootstrap_DefaultsToNoParent()
	{
		WorkflowInstanceBootstrap bootstrap = new() { ExecutionId = "e", ExecutionCreatedAt = DateTime.UtcNow, Name = "N", Version = "1.0" };

		Assert.Null(bootstrap.Parent);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void WorkflowEntityQuery_DefaultsToMetadataOnly()
	{
		WorkflowEntityQuery query = new();

		Assert.Equal(100, query.PageSize);
		Assert.False(query.IncludeState);
	}

	private static IEnumerable<Type> AllStoreInterfaces() =>
	[
		typeof(IWorkflowStore), typeof(IWorkflowStateStore), typeof(IWorkflowMessageTransport),
		typeof(IWorkflowStoreLifecycle), typeof(IWorkflowStoreMaintenance), typeof(IWorkAvailableSignal),
		typeof(IWorkflowEntityStore), typeof(IWorkflowApprovalStore), typeof(IWorkflowChangeFeed),
	];

	private static bool MentionsAny(Type type, Type[] forbidden)
	{
		if (forbidden.Contains(type))
		{
			return true;
		}

		// Unwrap Task<T>, IReadOnlyList<T> and friends — a forbidden type nested inside a generic is still on the
		// contract, and that is exactly how one would sneak in.
		return type.IsGenericType && type.GetGenericArguments().Any(argument => MentionsAny(argument, forbidden));
	}
}
