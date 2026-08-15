// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Diagnostics;

using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace GoldBull.Workflow;

/// <summary>
/// Registers a <see cref="Diagnostics.WorkflowWorkerHealthCheck"/> against one registered <see cref="WorkflowWorker"/>.
/// </summary>
public static class WorkflowHealthCheckExtensions
{
	/// <summary>Adds a health check that reports whether a registered <see cref="WorkflowWorker"/> is running.</summary>
	/// <param name="builder">The health checks builder to configure.</param>
	/// <param name="name">The health check's reported name — <c>GET /health</c> lists it under this.</param>
	/// <param name="serviceKey">The key the worker was registered under (e.g. <c>AddWorkflowWorker(..., serviceKey: routeSegment)</c>), or <see langword="null"/> for a non-keyed, single-worker deployment.</param>
	/// <param name="tags">Health check tags — e.g. <c>"ready"</c> vs. <c>"live"</c>, if the host distinguishes them.</param>
	/// <returns><paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="name"/> is <see langword="null"/>, empty, or whitespace.</exception>
	/// <remarks>
	/// A multi-worker host calls this once per configured key, alongside the matching <see cref="WorkflowServiceCollectionExtensions.AddWorkflowWorker"/>
	/// call for that same key.
	/// </remarks>
	public static IHealthChecksBuilder AddWorkflowWorkerHealthCheck(
		this IHealthChecksBuilder builder,
		string name,
		string? serviceKey = null,
		params string[] tags)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentException.ThrowIfNullOrWhiteSpace(name);

		return builder.Add(new HealthCheckRegistration(
			name,
			provider => new WorkflowWorkerHealthCheck(string.IsNullOrWhiteSpace(serviceKey)
				? provider.GetRequiredService<WorkflowWorker>()
				: provider.GetRequiredKeyedService<WorkflowWorker>(serviceKey)),
			failureStatus: null,
			tags));
	}
}
