// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using static GoldBull.Workflow.Steps.Rest.RestStepsServer;

namespace GoldBull.Workflow.Steps.Rest;

// A step delivered more often than the worker's limit may have sent its request already, so a write that the service
// cannot recognise is refused. Everything else is safe to send again and runs.
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RestOperationDeliveryTests
{
	[Theory]
	[InlineData("POST", false)]
	[InlineData("PUT", false)]
	[InlineData("PATCH", false)]
	[InlineData("DELETE", false)]
	// The header alone recognises nothing: the call has to pass a key.
	[InlineData("POST", true)]
	public async Task Run_KeylessWritePastTheLimit_FailsWithoutARequest(string method, bool header)
	{
		using RestStepsHost host = new();
		RestOperationDefinition operation = Operation(method) with { IdempotencyHeader = header ? "X-Key" : null };

		RestOperationException failure = await Assert.ThrowsAsync<RestOperationException>(() => RunAsync(host, operation, delivery: 11)).ConfigureAwait(true);

		Assert.Contains("delivery 11", failure.Message, StringComparison.Ordinal);
		Assert.Contains("limit of 10", failure.Message, StringComparison.Ordinal);
		Assert.Empty(host.Server.Requests);
	}

	[Theory]
	[InlineData("POST", false, null, 10, 10)]
	[InlineData("POST", false, "k-1", 11, 10)]
	[InlineData("POST", true, null, 11, 10)]
	[InlineData("GET", false, null, 11, 10)]
	[InlineData("HEAD", false, null, 11, 10)]
	[InlineData("OPTIONS", false, null, 11, 10)]
	// A limit of zero is no limit.
	[InlineData("POST", false, null, 1000, 0)]
	// A read that other workers abandoned many times, as in a rolling upgrade.
	[InlineData("GET", false, null, 300, 10)]
	public async Task Run_WhatIsSafeToSend_IsSent(string method, bool idempotent, string? key, int delivery, int limit)
	{
		using RestStepsHost host = new();
		host.Server.Respond = static _ => Answer("{}");
		RestOperationDefinition operation = Operation(method) with { Idempotent = idempotent, IdempotencyHeader = key is null ? null : "X-Key" };

		await RunAsync(host, operation, delivery, limit, key).ConfigureAwait(true);

		Assert.Single(host.Server.Requests);
	}

	private static RestOperationDefinition Operation(string method) => new() { Method = method, Path = "v1" };

	private static Task<string?> RunAsync(RestStepsHost host, RestOperationDefinition operation, int delivery, int limit = 10, string? key = null)
	{
		StepRunContext context = new()
		{
			Instance = new WorkflowInstanceId { InstanceId = "test" },
			StepName = "api/Rest/crm/op",
			DeliveryCount = delivery,
			MaxDeliveryAttempts = limit,
			CancellationToken = TestContext.Current.CancellationToken,
		};
		return host.Step(operation).Run(context, RestStepsHost.Input(arguments: null, key));
	}
}
