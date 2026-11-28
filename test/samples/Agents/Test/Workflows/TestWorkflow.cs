// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Agent.Test.Models;
using GoldBull.Agent.Test.Steps;

namespace GoldBull.Agent.Test.Workflows;

/// <summary>
/// Test workflow for validating workflow functionality and error handling.
/// </summary>
/// <remarks>
/// Exercises two differently-configured <see cref="ITestSteps"/> clients — one retryable, one plain — across
/// both its versioned step methods.
/// </remarks>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Workflow class is instantiated by Workflow framework")]
[Workflow(Name = nameof(TestWorkflow), Version = "V1")]
internal sealed class TestWorkflow : WorkflowBase<TestWorkflowInput, EmptyResult>
{
	private string _customStatusData = string.Empty;

	/// <summary>
	/// Executes the test workflow logic with multiple step clients.
	/// </summary>
	/// <param name="context">The workflow context.</param>
	/// <param name="input">The test input configuration.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns an <see cref="EmptyResult"/>.</returns>
	protected override async Task<EmptyResult> ExecuteAsync(WorkflowRunContext context, TestWorkflowInput input)
	{
		ArgumentNullException.ThrowIfNull(context);

		ITestSteps client1 = context.CreateRetryableClient<ITestSteps>(new(TimeSpan.FromSeconds(10), maxAttempts: 3), "service1");
		ITestSteps client2 = context.CreateClient<ITestSteps>("service2");

		await client1.StepV1Async(new("service1", context.CurrentUtcDateTime, TestFlags.None)).ConfigureAwait(true);
		_customStatusData += ";C1A1";

		await client2.StepV1Async(new("service2", context.CurrentUtcDateTime, TestFlags.None)).ConfigureAwait(true);
		_customStatusData += ";C2A1";

		await client1.StepV2Async(new("service1", context.CurrentUtcDateTime, TestFlags.None), []).ConfigureAwait(true);
		_customStatusData += ";C1A2";

		await client2.StepV2Async(new("service2", context.CurrentUtcDateTime, TestFlags.None), []).ConfigureAwait(true);
		_customStatusData += ";C2A2";

		return new();
	}

	/// <inheritdoc/>
	protected override object? OnGetStatus() => _customStatusData;
}
