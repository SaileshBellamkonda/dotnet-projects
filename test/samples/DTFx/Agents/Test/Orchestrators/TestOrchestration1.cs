// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Agent.DTFx.Test.Activities;
using GoldBull.Agent.DTFx.Test.Models;

namespace GoldBull.Agent.DTFx.Test.Orchestrators;

/// <summary>
/// Test orchestration class containing multiple versioned orchestration methods for DTFx testing.
/// </summary>
internal sealed class TestOrchestration1
{
	/// <summary>The jobs the database orchestration counts.</summary>
	private static readonly string[] _jobList = ["job_name_1", "job2"];

	/// <summary>A numeric list the database orchestration passes along although its statement never references it, to show that an unreferenced parameter does no harm.</summary>
	private static readonly double[] _unreferencedNumbers = [0, 1.1, 4.0987654321];

	/// <summary>
	/// Executes version 1 of the test orchestration.
	/// </summary>
	/// <param name="context">The orchestration context.</param>
	/// <param name="input">The test orchestration input.</param>
	/// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
	[Orchestration(Name = nameof(TestOrchestration1), Version = "V1")]
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Version 1 completes whatever its activities do; their failures stay visible in the history.")]
	public static async Task ExecuteV1Async(EOrchestrationContext context, TestOrchInput input)
	{
		try
		{
			ITestActivities client1 = context.CreateClient<ITestActivities>("service1");

			// The generic activity parses the JSON text into the model; the follow-up call is only made when the generic activity did not fail.
			_ = await client1.ActivityV3Async<TestModel01>("""
					{
						"ServiceName": "service1",
						"Start": "2025-12-31T23:59:59Z",
						"Flags": 0
					}
					""").ConfigureAwait(true);
			_ = await client1.ActivityV1Async(new("service1", context.CurrentUtcDateTime, TestFlags.SkipContent)).ConfigureAwait(true);
		}
		catch (Exception ex)
		{
			// Swallowed on purpose: version 1 completes whatever its activities do, and the history records what failed.
			_ = ex;
		}
	}

	/// <summary>
	/// Executes version 2 of the test orchestration using HTTP activities.
	/// </summary>
	/// <param name="context">The orchestration context.</param>
	/// <param name="input">The test orchestration input.</param>
	/// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
	[Orchestration(Name = nameof(TestOrchestration1), Version = "V2")]
	public static async Task ExecuteV2Async(EOrchestrationContext context, TestOrchInput input)
	{
		IJsonHttpActivities httpActivities1 = context.CreateClient<IJsonHttpActivities>("Weather");

		_ = await httpActivities1.GetV1Async(new("WeatherForecast", null, null) { Options = JsonHttpRequestOptions.OnErrorReturnContent }).ConfigureAwait(true);
	}

	/// <summary>
	/// Executes version 3 of the test orchestration using database activities.
	/// </summary>
	/// <param name="context">The orchestration context.</param>
	/// <param name="input">The test orchestration input.</param>
	/// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
	[Orchestration(Name = nameof(TestOrchestration1), Version = "V3")]
	public static async Task ExecuteV3Async(EOrchestrationContext context, TestOrchInput input)
	{
		IDatabaseActivities activities = context.CreateClient<IDatabaseActivities>("PTest");

		_ = await activities.ExecuteScalarV2Async("SELECT COUNT(*) FROM autosys_list where job_name = ANY(@jobList)", new()
		{
			{"@jobList", _jobList },
			{"@jobList1", _unreferencedNumbers }
		}).ConfigureAwait(true);
	}
}
