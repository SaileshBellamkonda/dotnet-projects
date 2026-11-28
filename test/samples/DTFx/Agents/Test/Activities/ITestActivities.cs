// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Agent.DTFx.Test.Models;

namespace GoldBull.Agent.DTFx.Test.Activities;

/// <summary>
/// Defines test activities for validating DTFx workflow functionality.
/// </summary>
internal interface ITestActivities
{
	/// <summary>
	/// Version 1 test activity that processes a <see cref="TestModel01"/> input.
	/// </summary>
	/// <param name="input">The test data to process.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the processed result.</returns>
	[Activity(Name = "TestActivities", Version = "V1")]
	Task<TestModel01> ActivityV1Async(TestModel01 input);

	/// <summary>
	/// Version 2 test activity with field filtering.
	/// </summary>
	/// <param name="input">The test data to process.</param>
	/// <param name="fields">Field names to include.</param>
	/// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
	[Activity(Name = "TestActivities", Version = "V2")]
	Task ActivityV2Async(TestModel01 input, IEnumerable<string> fields);

	/// <summary>
	/// Version 3 generic test activity.
	/// </summary>
	/// <typeparam name="T">The target type for deserialization.</typeparam>
	/// <param name="input">String input data to process.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns a nullable instance of <typeparamref name="T"/>.</returns>
	[Activity(Name = "TestActivities", Version = "V3")]
	Task<T?> ActivityV3Async<T>(string input);
}
