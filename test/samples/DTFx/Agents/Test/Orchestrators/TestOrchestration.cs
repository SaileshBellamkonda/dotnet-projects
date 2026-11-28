// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Agent.DTFx.Test.Activities;
using GoldBull.Agent.DTFx.Test.Models;

namespace GoldBull.Agent.DTFx.Test.Orchestrators;

/// <summary>
/// Test orchestration for validating DTFx workflow functionality and error handling.
/// </summary>
/// <remarks>
/// Tests multiple activity clients with different configurations, retry policies, and exception handling patterns. The custom status is a trail of the activity calls that failed
/// (<c>;C1A1</c> for the first activity of the first client, and so on), so a run in which every call succeeds leaves it empty.
/// </remarks>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Orchestration class is instantiated by DTFx framework")]
[Orchestration(Name = nameof(TestOrchestration), Version = "V1")]
internal sealed class TestOrchestration : OrchestrationBase<TestOrchInput, EmptyResult>
{
	private string _customStatusData = string.Empty;

	/// <summary>
	/// Executes the test orchestration logic with multiple activity clients.
	/// </summary>
	/// <param name="context">The orchestration context.</param>
	/// <param name="input">The test input configuration.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns an <see cref="EmptyResult"/>.</returns>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Test orchestration intentionally catches all exceptions to validate error handling patterns")]
	protected override async Task<EmptyResult> ExecuteAsync(EOrchestrationContext context, TestOrchInput input)
	{
		ITestActivities client1 = context.CreateRetryableClient<ITestActivities>(new(TimeSpan.FromSeconds(10), 3), "service1");
		ITestActivities client2 = context.CreateClient<ITestActivities>("service2");

		try
		{
			_ = await client1.ActivityV1Async(new("service1", context.CurrentUtcDateTime, TestFlags.None)).ConfigureAwait(true);
		}
		catch
		{
			_customStatusData += ";C1A1";
		}
		try
		{
			await client2.ActivityV1Async(new("service2", context.CurrentUtcDateTime, TestFlags.None)).ConfigureAwait(true);
		}
		catch
		{
			_customStatusData += ";C2A1";
		}
		IEnumerable<string> fields = [];
		try
		{
			await client1.ActivityV2Async(new("service1", context.CurrentUtcDateTime, TestFlags.None), fields).ConfigureAwait(true);
		}
		catch
		{
			_customStatusData += ";C1A2";
		}
		try
		{
			await client2.ActivityV2Async(new("service2", context.CurrentUtcDateTime, TestFlags.None), []).ConfigureAwait(true);
		}
		catch
		{
			_customStatusData += ";C2A2";
		}

		return new();
	}

	/// <inheritdoc/>
	public override string OnGetStatus()
	{
		return _customStatusData;
	}
}
