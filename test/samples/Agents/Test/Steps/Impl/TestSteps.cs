// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Agent.Test.Models;

namespace GoldBull.Agent.Test.Steps.Impl;

/// <summary>
/// Test steps implementation for workflow testing.
/// </summary>
[SuppressMessage("Performance", "CA1848:Use the LoggerMessage delegates", Justification = "Test-only logging; not worth a source-generated LoggerMessage for this volume.")]
[SuppressMessage("Performance", "CA1873:Avoid potentially expensive logging", Justification = "Test-only logging; the interpolated arguments (a name, a short string, a small flags enum) are trivially cheap to evaluate.")]
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Instantiated via dependency injection (AddKeyedTransient<ITestSteps, TestSteps>).")]
internal sealed class TestSteps : ITestSteps
{
	private readonly Meter _meterV1;
	private readonly Meter _meterV2;
	private readonly ILogger<TestSteps> _logger;
	private readonly Counter<long> _stepV1;
	private readonly Counter<long> _stepV2;

	/// <summary>
	/// Initializes a new instance of the <see cref="TestSteps"/> class.
	/// </summary>
	/// <param name="logger">The logger instance.</param>
	/// <param name="meterFactory">The meter factory for creating metrics.</param>
	public TestSteps(ILogger<TestSteps> logger, IMeterFactory meterFactory)
	{
		_logger = logger;
		_meterV1 = meterFactory.Create(nameof(TestSteps), "V1");
		_meterV2 = meterFactory.Create(nameof(TestSteps), "V2");
		_stepV1 = _meterV1.CreateCounter<long>("test_step");
		_stepV2 = _meterV2.CreateCounter<long>("test_step");
	}

	/// <inheritdoc/>
	public Task<TestModel01> StepV1Async(TestModel01 input)
	{
		ArgumentNullException.ThrowIfNull(input);

		_stepV1.Add(1);
		_logger.LogInformation("Running {Arg1} : {Arg2} : {Arg3}", nameof(StepV1Async), input.ServiceName, input.Flags);
		if ((input.Flags & TestFlags.OnErrorRaiseException) == TestFlags.OnErrorRaiseException
			&& input.Start < DateTime.Now.AddSeconds(30))
		{
			throw new StepFailureException("Error in step", failureDetails: null);
		}

		return Task.FromResult(input);
	}

	/// <inheritdoc/>
	public Task StepV2Async(TestModel01 input, IEnumerable<string> fields)
	{
		ArgumentNullException.ThrowIfNull(input);

		_stepV2.Add(1);
		_logger.LogInformation("Running {Arg1} : {Arg2} : {Arg3}", nameof(StepV2Async), input.ServiceName, input.Flags);
		if ((input.Flags & TestFlags.OnErrorRaiseException) == TestFlags.OnErrorRaiseException
			&& input.Start < DateTime.Now.AddSeconds(30))
		{
			throw new StepFailureException("Error in step", failureDetails: null);
		}

		return Task.CompletedTask;
	}

	/// <inheritdoc/>
	public Task<T?> StepV3Async<T>(string input) => Task.FromResult(JsonSerializer.Deserialize<T>(input));
}
