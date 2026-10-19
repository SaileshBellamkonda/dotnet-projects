// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Internal;

/// <summary>
/// Behavior coverage for <see cref="StepClientProxy"/>: step-name/version resolution from
/// <see cref="StepAttribute"/>, service-key prefixing, <see cref="CancellationToken"/> filtering, the
/// generic-method <c>[[typeNames],[args]]</c> wire shape, and error paths.
/// </summary>
public sealed class StepClientProxyTests
{
	/// <summary>
	/// Guards the reflection literal the proxy binds at type load.
	/// </summary>
	/// <remarks>
	/// <see cref="StepClientProxy"/> looks <c>ScheduleStep</c> up by name and parameter types in a static
	/// initializer. If that lookup ever stops matching — a renamed method, a changed parameter list — the failure
	/// is a <see cref="TypeInitializationException"/> raised the first time anything touches the type, which
	/// points at the consumer rather than at the binding. Resolving it here makes the failure name itself.
	/// <para>
	/// The parameter types matter more than they look: the method is declared
	/// <c>(string, string?, params object?[])</c>, and this asserts that the nullable annotations (erased at
	/// runtime) and <c>params</c> (an attribute, not part of the signature) leave <c>object[]</c> as the type to
	/// ask for.
	/// </para>
	/// </remarks>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ScheduleStep_IsResolvableByTheSignatureTheProxyBindsTo()
	{
		MethodInfo? resolved = typeof(WorkflowRunContext).GetMethod(
			nameof(WorkflowRunContext.ScheduleStep),
			BindingFlags.Instance | BindingFlags.Public,
			[typeof(string), typeof(string), typeof(object[])]);

		Assert.NotNull(resolved);
		Assert.True(resolved.IsGenericMethodDefinition);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task DoWorkAsync_ForATaskOfTResultMethod_SchedulesUsingTheStepAttributesNameAndVersion()
	{
		RecordingRunContext recording = new() { NextResult = "scheduled-result" };
		ITestSteps client = StepClientProxy.Create<ITestSteps>(recording, null);

		string result = await client.DoWorkAsync("payload");

		Assert.Equal("scheduled-result", result);
		(string name, string? version, object?[] parameters) = Assert.Single(recording.ScheduleCalls);
		Assert.Equal("DoWork", name);
		Assert.Equal("1.0", version);
		Assert.Equal(["payload"], parameters);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task DoVoidWorkAsync_ForABareTaskMethod_SchedulesAsTaskOfObject()
	{
		RecordingRunContext recording = new() { NextResult = null };
		ITestSteps client = StepClientProxy.Create<ITestSteps>(recording, null);

		await client.DoVoidWorkAsync("payload");

		(string name, string? version, object?[] parameters) = Assert.Single(recording.ScheduleCalls);
		Assert.Equal("DoVoidWork", name);
		Assert.Equal("1.0", version);
		Assert.Equal(["payload"], parameters);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task DoWorkWithTokenAsync_GivenACancellationToken_ExcludesItFromTheScheduledArguments()
	{
		RecordingRunContext recording = new() { NextResult = "ok" };
		ITestSteps client = StepClientProxy.Create<ITestSteps>(recording, null);

		await client.DoWorkWithTokenAsync("payload", CancellationToken.None);

		(_, _, object?[] parameters) = Assert.Single(recording.ScheduleCalls);
		Assert.Equal(["payload"], parameters);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task DoWorkAsync_WithAnAttemptTimeout_SchedulesThroughTheOptionsOverload()
	{
		RecordingRunContext recording = new() { NextResult = "scheduled-result" };
		ITestSteps client = StepClientProxy.Create<ITestSteps>(recording, null, new StepCallOptions { AttemptTimeout = TimeSpan.FromSeconds(30) });

		string result = await client.DoWorkAsync("payload");

		Assert.Equal("scheduled-result", result);
		Assert.Empty(recording.ScheduleCalls);
		(string name, string? version, StepScheduleOptions options, object?[] parameters) = Assert.Single(recording.ScheduleCallsWithOptions);
		Assert.Equal("DoWork", name);
		Assert.Equal("1.0", version);
		Assert.Equal(TimeSpan.FromSeconds(30), options.AttemptTimeout);
		Assert.Equal(["payload"], parameters);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task DoVoidWorkAsync_WithAnAttemptTimeout_SchedulesThroughTheOptionsOverload()
	{
		RecordingRunContext recording = new() { NextResult = null };
		ITestSteps client = StepClientProxy.Create<ITestSteps>(recording, null, new StepCallOptions { AttemptTimeout = TimeSpan.FromSeconds(30) });

		await client.DoVoidWorkAsync("payload");

		Assert.Empty(recording.ScheduleCalls);
		(string name, _, StepScheduleOptions options, _) = Assert.Single(recording.ScheduleCallsWithOptions);
		Assert.Equal("DoVoidWork", name);
		Assert.Equal(TimeSpan.FromSeconds(30), options.AttemptTimeout);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task DoWorkAsync_WithCallOptionsButNoAttemptTimeout_StillUsesThePlainOverload()
	{
		RecordingRunContext recording = new() { NextResult = "scheduled-result" };
		ITestSteps client = StepClientProxy.Create<ITestSteps>(recording, null, new StepCallOptions());

		await client.DoWorkAsync("payload");

		Assert.Empty(recording.ScheduleCallsWithOptions);
		Assert.Single(recording.ScheduleCalls);
	}

	/// <summary>
	/// <see cref="StepClientProxy.DeadlineAbandonToken"/> is how an enclosing <see cref="StepDeadlineProxy"/> reaches
	/// down to abandon a call's local wait; this proves the merge into <see cref="StepScheduleOptions.AbandonToken"/>
	/// without needing a full proxy composition.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task DoWorkAsync_WithADeadlineAbandonTokenSet_SchedulesThroughTheOptionsOverload()
	{
		RecordingRunContext recording = new() { NextResult = "scheduled-result" };
		ITestSteps client = StepClientProxy.Create<ITestSteps>(recording, null);
		using CancellationTokenSource abandon = new();
		((IStepDeadlineTarget)(object)client).DeadlineAbandonToken = abandon.Token;

		string result = await client.DoWorkAsync("payload");

		Assert.Equal("scheduled-result", result);
		Assert.Empty(recording.ScheduleCalls);
		(_, _, StepScheduleOptions options, _) = Assert.Single(recording.ScheduleCallsWithOptions);
		Assert.Null(options.AttemptTimeout);
		Assert.Equal(abandon.Token, options.AbandonToken);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task DoWorkAsync_GivenAServiceKey_PrefixesTheStepName()
	{
		RecordingRunContext recording = new() { NextResult = "ok" };
		ITestSteps client = StepClientProxy.Create<ITestSteps>(recording, "tenant-a");

		await client.DoWorkAsync("payload");

		(string name, _, _) = Assert.Single(recording.ScheduleCalls);
		Assert.Equal("tenant-a/DoWork", name);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task DoGenericWorkAsync_ForAGenericMethod_SchedulesTheTypeNamesAndArgumentsPair()
	{
		RecordingRunContext recording = new() { NextResult = "generic-result" };
		ITestSteps client = StepClientProxy.Create<ITestSteps>(recording, null);

		string result = await client.DoGenericWorkAsync<string>("payload");

		Assert.Equal("generic-result", result);
		(_, _, object?[] parameters) = Assert.Single(recording.ScheduleCalls);
		object[] invocationArray = Assert.IsType<object[]>(parameters);
		string[] typeNames = Assert.IsType<string[]>(invocationArray[0]);
		Assert.Equal("System.String, System.Private.CoreLib", Assert.Single(typeNames));
		object[] arguments = Assert.IsType<object[]>(invocationArray[1]);
		Assert.Equal(["payload"], arguments);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task DoGenericWorkAsync_WithAnAttemptTimeout_SchedulesThroughTheOptionsOverload()
	{
		RecordingRunContext recording = new() { NextResult = "generic-result" };
		ITestSteps client = StepClientProxy.Create<ITestSteps>(recording, null, new StepCallOptions { AttemptTimeout = TimeSpan.FromSeconds(30) });

		string result = await client.DoGenericWorkAsync<string>("payload");

		Assert.Equal("generic-result", result);
		Assert.Empty(recording.ScheduleCalls);
		(_, _, StepScheduleOptions options, object?[] parameters) = Assert.Single(recording.ScheduleCallsWithOptions);
		Assert.Equal(TimeSpan.FromSeconds(30), options.AttemptTimeout);
		object[] invocationArray = Assert.IsType<object[]>(parameters);
		object[] arguments = Assert.IsType<object[]>(invocationArray[1]);
		Assert.Equal(["payload"], arguments);
	}

	/// <summary>
	/// A generic method returning a bare <see cref="Task"/> is scheduled with the same <c>[typeNames, arguments]</c>
	/// pair as one returning <see cref="Task{TResult}"/>: <see cref="MethodStep"/> cannot close the generic method,
	/// or find the first real argument, from anything else.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task DoGenericVoidWorkAsync_ForAGenericBareTaskMethod_SchedulesTheTypeNamesAndArgumentsPair()
	{
		RecordingRunContext recording = new() { NextResult = null };
		ITestSteps client = StepClientProxy.Create<ITestSteps>(recording, null);

		await client.DoGenericVoidWorkAsync(42, "payload");

		(string name, string? version, object?[] parameters) = Assert.Single(recording.ScheduleCalls);
		Assert.Equal("DoGenericVoidWork", name);
		Assert.Equal("1.0", version);
		object[] invocationArray = Assert.IsType<object[]>(parameters);
		string[] typeNames = Assert.IsType<string[]>(invocationArray[0]);
		Assert.Equal("System.Int32, System.Private.CoreLib", Assert.Single(typeNames));
		object[] arguments = Assert.IsType<object[]>(invocationArray[1]);
		Assert.Equal([42, "payload"], arguments);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task DoGenericVoidWorkAsync_WithAnAttemptTimeout_SchedulesTheTypeNamesAndArgumentsPairThroughTheOptionsOverload()
	{
		RecordingRunContext recording = new() { NextResult = null };
		ITestSteps client = StepClientProxy.Create<ITestSteps>(recording, null, new StepCallOptions { AttemptTimeout = TimeSpan.FromSeconds(30) });

		await client.DoGenericVoidWorkAsync(42, "payload");

		Assert.Empty(recording.ScheduleCalls);
		(string name, _, StepScheduleOptions options, object?[] parameters) = Assert.Single(recording.ScheduleCallsWithOptions);
		Assert.Equal("DoGenericVoidWork", name);
		Assert.Equal(TimeSpan.FromSeconds(30), options.AttemptTimeout);
		object[] invocationArray = Assert.IsType<object[]>(parameters);
		string[] typeNames = Assert.IsType<string[]>(invocationArray[0]);
		Assert.Equal("System.Int32, System.Private.CoreLib", Assert.Single(typeNames));
		object[] arguments = Assert.IsType<object[]>(invocationArray[1]);
		Assert.Equal([42, "payload"], arguments);
	}

	/// <summary>
	/// Feeds what the proxy schedules for a generic bare-<see cref="Task"/> method through the payload serializer
	/// into <see cref="MethodStep"/>, the two halves of the format contract, and checks the step runs closed over the
	/// right type with the right arguments.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RecordAsync_ForAGenericBareTaskMethod_RoundTripsThroughMethodStep()
	{
		RecordingRunContext recording = new() { NextResult = null };
		IRoundTripSteps client = StepClientProxy.Create<IRoundTripSteps>(recording, null);
		RoundTripSteps implementation = new();

		await client.RecordAsync(42, "payload");
		string? input = new JsonPayloadSerializer().Serialize(Assert.Single(recording.ScheduleCalls).Parameters);
		MethodStep step = new(implementation, typeof(RoundTripSteps).GetMethod(nameof(RoundTripSteps.RecordAsync))!);
		string? result = await step.Run(new StepRunContext { Instance = recording.Instance }, input);

		Assert.Null(result);
		Assert.Equal((typeof(int), (object)42, "payload"), Assert.Single(implementation.Calls));
	}

	/// <summary>The same round trip for <see cref="Task{TResult}"/>, which always carried the pair, so the two shapes are pinned together.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task DescribeAsync_ForAGenericTaskOfTResultMethod_RoundTripsThroughMethodStep()
	{
		RecordingRunContext recording = new() { NextResult = null };
		IRoundTripSteps client = StepClientProxy.Create<IRoundTripSteps>(recording, null);
		RoundTripSteps implementation = new();

		_ = await client.DescribeAsync(42, "payload");
		string? input = new JsonPayloadSerializer().Serialize(Assert.Single(recording.ScheduleCalls).Parameters);
		MethodStep step = new(implementation, typeof(RoundTripSteps).GetMethod(nameof(RoundTripSteps.DescribeAsync))!);
		string? result = await step.Run(new StepRunContext { Instance = recording.Instance }, input);

		Assert.Equal("\"System.Int32|42|payload\"", result);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task MissingAttributeAsync_ForAMethodWithNoStepAttribute_ThrowsInvalidOperationException()
	{
		ITestSteps client = StepClientProxy.Create<ITestSteps>(new RecordingRunContext(), null);

		await Assert.ThrowsAsync<InvalidOperationException>(() => client.MissingAttributeAsync("payload"));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void NotATaskMethod_ForANonTaskReturnType_ThrowsInvalidOperationException()
	{
		ITestSteps client = StepClientProxy.Create<ITestSteps>(new RecordingRunContext(), null);

		Assert.Throws<InvalidOperationException>(() => client.NotATaskMethod("payload"));
	}

	/// <summary>
	/// A step interface exercising every <see cref="StepClientProxy"/> code path: plain and generic
	/// scheduling, <see cref="CancellationToken"/> filtering, service-key prefixing, and the two error paths
	/// (missing <see cref="StepAttribute"/>, non-<see cref="Task"/> return type).
	/// </summary>
	internal interface ITestSteps
	{
		[Step(Name = "DoWork", Version = "1.0")]
		Task<string> DoWorkAsync(string input);

		[Step(Name = "DoVoidWork", Version = "1.0")]
		Task DoVoidWorkAsync(string input);

		[Step(Name = "DoWorkWithToken", Version = "1.0")]
		Task<string> DoWorkWithTokenAsync(string input, CancellationToken cancellationToken);

		[Step(Name = "DoGenericWork", Version = "1.0")]
		Task<TResult> DoGenericWorkAsync<TResult>(string input);

		[Step(Name = "DoGenericVoidWork", Version = "1.0")]
		Task DoGenericVoidWorkAsync<T>(T first, string second);

		Task<string> MissingAttributeAsync(string input);

		[Step(Name = "NotATask", Version = "1.0")]
		string NotATaskMethod(string input);
	}

	/// <summary>A generic step interface for the proxy-to-<see cref="MethodStep"/> round trip: one bare-<see cref="Task"/> and one <see cref="Task{TResult}"/> method.</summary>
	internal interface IRoundTripSteps
	{
		[Step(Name = "Record", Version = "1.0")]
		Task RecordAsync<T>(T first, string second);

		[Step(Name = "Describe", Version = "1.0")]
		Task<string> DescribeAsync<T>(T first, string second);
	}

	/// <summary>The implementation <see cref="MethodStep"/> invokes in the round trip, remembering what it was closed over and called with.</summary>
	internal sealed class RoundTripSteps
	{
		public List<(Type Type, object? First, string Second)> Calls { get; } = [];

		public Task RecordAsync<T>(T first, string second)
		{
			Calls.Add((typeof(T), first, second));
			return Task.CompletedTask;
		}

		public static Task<string> DescribeAsync<T>(T first, string second)
			=> Task.FromResult($"{typeof(T).FullName}|{first}|{second}");
	}

	/// <summary>
	/// A minimal <see cref="WorkflowRunContext"/> recording every <see cref="ScheduleStep{TResult}"/> call it
	/// receives — every other member throws, since nothing here exercises them.
	/// </summary>
	internal sealed class RecordingRunContext : WorkflowRunContext
	{
		public List<(string Name, string? Version, object?[] Parameters)> ScheduleCalls { get; } = [];

		public List<(string Name, string? Version, StepScheduleOptions Options, object?[] Parameters)> ScheduleCallsWithOptions { get; } = [];

		public object? NextResult { get; set; }

		public override WorkflowInstanceId Instance { get; } = new() { InstanceId = "proxy-test-instance", ExecutionId = "proxy-test-execution" };

		public override bool IsReplaying => false;

		public override DateTime CurrentUtcDateTime => new(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc);

		public override Task<IAsyncDisposable> LockEntities(IReadOnlyList<string> instanceIds) => throw new NotSupportedException();

		public override Task<TResult> CallEntity<TResult>(string instanceId, string operationName, object? input) => throw new NotSupportedException();

		public override Task<TResult> ScheduleStep<TResult>(string name, string? version, params object?[] parameters)
		{
			ScheduleCalls.Add((name, version, parameters));
			return Task.FromResult((TResult)NextResult!);
		}

		public override Task<TResult> ScheduleStep<TResult>(string name, string? version, StepScheduleOptions options, params object?[] parameters)
		{
			ScheduleCallsWithOptions.Add((name, version, options, parameters));
			return Task.FromResult((TResult)NextResult!);
		}

		public override Task<TResult> CreateSubWorkflow<TResult>(string name, string? version, string? instanceId, object? input) => throw new NotSupportedException();

		public override Task<T> CreateTimer<T>(DateTime fireAt, T state, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public override Task<T> ReceiveEvent<T>(string name, TimeSpan? timeout = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public override void SendEvent(string instanceId, string eventName, object? eventData, DateTime? deliverAt = null) => throw new NotSupportedException();

		public override string GetVersion(string versionKey, string currentVersion) => throw new NotSupportedException();

		public override void SetDeadline(DateTime deadline) => throw new NotSupportedException();

		public override void ContinueAsNew(object? input, string? newVersion = null, bool carryUnreceivedEvents = false, bool carryVersions = false) => throw new NotSupportedException();

		public override Guid NewGuid() => Guid.Empty;
	}
}
