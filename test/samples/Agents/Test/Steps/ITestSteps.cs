// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Agent.Test.Models;

namespace GoldBull.Agent.Test.Steps;

/// <summary>
/// Defines test steps for validating workflow functionality.
/// </summary>
internal interface ITestSteps
{
	/// <summary>
	/// Version 1 test step that processes a <see cref="TestModel01"/> input.
	/// </summary>
	/// <param name="input">The test data to process.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the processed result.</returns>
	[Step(Name = "TestSteps", Version = "V1")]
	Task<TestModel01> StepV1Async(TestModel01 input);

	/// <summary>
	/// Version 2 test step with field filtering.
	/// </summary>
	/// <param name="input">The test data to process.</param>
	/// <param name="fields">Field names to include.</param>
	/// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
	[Step(Name = "TestSteps", Version = "V2")]
	Task StepV2Async(TestModel01 input, IEnumerable<string> fields);

	/// <summary>
	/// Version 3 generic test step.
	/// </summary>
	/// <typeparam name="T">The target type for deserialization.</typeparam>
	/// <param name="input">String input data to process.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns a nullable instance of <typeparamref name="T"/>.</returns>
	[Step(Name = "TestSteps", Version = "V3")]
	Task<T?> StepV3Async<T>(string input);
}
