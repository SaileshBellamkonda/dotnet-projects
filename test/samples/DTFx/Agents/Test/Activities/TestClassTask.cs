// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Agent.DTFx.Test.Models;

namespace GoldBull.Agent.DTFx.Test.Activities;

/// <summary>
/// Test activity implementation for validating DTFx activity patterns.
/// </summary>
/// <remarks>
/// The class-based counterpart of the interface-based <see cref="ITestActivities"/>: one activity, derived from <see cref="ActivityBase{TInput, TResult}"/>, that records one measurement,
/// simulates a little work and fails when its input carries <see cref="TestFlags.OnErrorRaiseException"/>.
/// </remarks>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Instantiated by the Durable Task worker when it registers the annotated activity.")]
[Activity(Name = nameof(TestClassTask), Version = "v1")]
internal sealed partial class TestClassTask : ActivityBase<TestModel01, EmptyResult>
{
	/// <summary>The time the activity spends on its simulated work.</summary>
	private const int SIMULATED_WORK_MILLISECONDS = 25;

	private readonly ILogger<TestClassTask> _logger;
	private readonly Meter _meter;
	private readonly Counter<long> _counter;

	/// <summary>
	/// Initializes a new instance of the <see cref="TestClassTask"/> class.
	/// </summary>
	/// <param name="logger">The logger instance.</param>
	/// <param name="meterFactory">The meter factory for creating metrics.</param>
	public TestClassTask(ILogger<TestClassTask> logger, IMeterFactory meterFactory)
	{
		_logger = logger;
		_meter = meterFactory.Create(nameof(TestClassTask), "v1");
		_counter = _meter.CreateCounter<long>("test_class_activity");
	}

	/// <summary>
	/// Executes the test activity logic.
	/// </summary>
	/// <param name="context">The task execution context.</param>
	/// <param name="input">The test input data.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns an <see cref="EmptyResult"/>.</returns>
	/// <remarks>
	/// The orchestration and execution ids of the context are not tagged on the counter: they are unbounded and would mint a new metric series for every run.
	/// </remarks>
	[SuppressMessage("Usage", "CA2201:Do not raise reserved exception types", Justification = "The activity raises a plain exception on purpose, to show how an unexpected failure reaches the orchestration.")]
	protected override async Task<EmptyResult> ExecuteAsync(TaskContext context, TestModel01 input)
	{
		ArgumentNullException.ThrowIfNull(input);

		_counter.Add(1);
		LogRunning(nameof(TestClassTask));
		await Task.Delay(SIMULATED_WORK_MILLISECONDS).ConfigureAwait(false);
		if ((input.Flags & TestFlags.OnErrorRaiseException) == TestFlags.OnErrorRaiseException)
		{
			throw new ApplicationException("Testing exception");
		}

		return new();
	}

	[LoggerMessage(Level = LogLevel.Information, Message = "Running {ActivityName}")]
	private partial void LogRunning(string activityName);
}
