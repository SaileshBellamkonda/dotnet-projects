// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Agent.DTFx.Test.Models;

namespace GoldBull.Agent.DTFx.Test.Activities.Impl;

/// <summary>
/// Test activities implementation for DTFx workflow testing.
/// </summary>
/// <remarks>
/// Every versioned activity records one measurement on a counter of its own version's meter, so a test can tell that an activity really ran and not only that the orchestration
/// around it completed. The first two versions simulate a little work before they answer.
/// </remarks>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Instantiated through dependency injection (the keyed transient registration of ITestActivities).")]
internal sealed partial class TestActivities : ITestActivities
{
	/// <summary>The time the versioned activities spend on their simulated work.</summary>
	private const int SIMULATED_WORK_MILLISECONDS = 25;

	/// <summary>The window after which a start time no longer raises the simulated failure of <see cref="TestFlags.OnErrorRaiseException"/>.</summary>
	private const int FAILURE_WINDOW_SECONDS = 30;

	private readonly Meter _meterV1;
	private readonly Meter _meterV2;
	private readonly ILogger<TestActivities> _logger;
	private readonly Counter<long> _activityV1;
	private readonly Counter<long> _activityV2;

	/// <summary>
	/// Initializes a new instance of the <see cref="TestActivities"/> class.
	/// </summary>
	/// <param name="logger">The logger instance.</param>
	/// <param name="meterFactory">The meter factory for creating metrics.</param>
	public TestActivities(ILogger<TestActivities> logger, IMeterFactory meterFactory)
	{
		_logger = logger;
		_meterV1 = meterFactory.Create(nameof(TestActivities), "V1");
		_meterV2 = meterFactory.Create(nameof(TestActivities), "V2");
		_activityV1 = _meterV1.CreateCounter<long>("test_activity");
		_activityV2 = _meterV2.CreateCounter<long>("test_activity");
	}

	/// <inheritdoc/>
	public async Task<TestModel01> ActivityV1Async(TestModel01 input)
	{
		ArgumentNullException.ThrowIfNull(input);

		_activityV1.Add(1);
		LogRunning(nameof(ActivityV1Async), input.ServiceName, input.Flags);
		ThrowWhenFailureIsRequested(input);
		await Task.Delay(SIMULATED_WORK_MILLISECONDS).ConfigureAwait(false);
		return input;
	}

	/// <inheritdoc/>
	public async Task ActivityV2Async(TestModel01 input, IEnumerable<string> fields)
	{
		ArgumentNullException.ThrowIfNull(input);

		_activityV2.Add(1);
		LogRunning(nameof(ActivityV2Async), input.ServiceName, input.Flags);
		ThrowWhenFailureIsRequested(input);
		await Task.Delay(SIMULATED_WORK_MILLISECONDS).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public Task<T?> ActivityV3Async<T>(string input)
	{
		ArgumentNullException.ThrowIfNull(input);

		return Task.FromResult(JObject.Parse(input).ToObject<T>());
	}

	/// <summary>
	/// Raises the simulated failure when the input asks for it: <see cref="TestFlags.OnErrorRaiseException"/> is set and the start time is less than thirty seconds away (an earlier
	/// start, or none that lies further ahead, fails).
	/// </summary>
	/// <param name="input">The activity input.</param>
	/// <exception cref="DurableTaskFailureException">The input asks for the failure.</exception>
	private static void ThrowWhenFailureIsRequested(TestModel01 input)
	{
		if ((input.Flags & TestFlags.OnErrorRaiseException) == TestFlags.OnErrorRaiseException
			&& input.Start < DateTime.UtcNow.AddSeconds(FAILURE_WINDOW_SECONDS))
		{
			throw new DurableTaskFailureException("Error in activity");
		}
	}

	[LoggerMessage(Level = LogLevel.Information, Message = "Running {ActivityName} : {ServiceName} : {Flags}")]
	private partial void LogRunning(string activityName, string serviceName, TestFlags flags);
}
