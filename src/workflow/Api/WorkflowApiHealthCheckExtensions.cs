// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Api.Diagnostics;

using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Registers an <see cref="Diagnostics.WorkflowStoreHealthCheck"/> against one task hub's store.
/// </summary>
public static class WorkflowApiHealthCheckExtensions
{
	/// <summary>Adds a health check that probes one task hub's <see cref="IWorkflowStateStore"/>.</summary>
	/// <param name="builder">The health checks builder to configure.</param>
	/// <param name="name">The health check's reported name — <c>GET /health</c> lists it under this.</param>
	/// <param name="serviceKey">The task hub's route segment, matching whatever key its store was registered under (e.g. <c>AddPostgreSqlWorkflowStore(..., serviceKey: routeSegment)</c>), or <see langword="null"/> for a non-keyed, single-hub deployment.</param>
	/// <param name="tags">Health check tags — e.g. <c>"ready"</c> vs. <c>"live"</c>, if the host distinguishes them.</param>
	/// <returns><paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="name"/> is <see langword="null"/>, empty, or whitespace.</exception>
	/// <remarks>
	/// A multi-hub host calls this once per configured <c>TaskHubs</c> entry, inside the same loop that already
	/// registers each hub's store and client — mirroring that loop's own per-hub, per-key registration shape rather
	/// than inventing a second one.
	/// </remarks>
	public static IHealthChecksBuilder AddWorkflowStoreHealthCheck(
		this IHealthChecksBuilder builder,
		string name,
		string? serviceKey = null,
		params string[] tags)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentException.ThrowIfNullOrWhiteSpace(name);

		// Resolved as IWorkflowStore, not IWorkflowStateStore: a host registers exactly one keyed service per hub
		// (AddPostgreSqlWorkflowStore et al. all register IWorkflowStore), and IWorkflowStore already extends
		// IWorkflowStateStore — the same resolve-the-registered-type-then-narrow shape WorkflowEndpoints itself
		// uses (ResolveState), rather than asking DI for a type nothing was ever registered under.
		return builder.Add(new HealthCheckRegistration(
			name,
			provider => new WorkflowStoreHealthCheck(string.IsNullOrWhiteSpace(serviceKey)
				? provider.GetRequiredService<IWorkflowStore>()
				: provider.GetRequiredKeyedService<IWorkflowStore>(serviceKey)),
			failureStatus: null,
			tags));
	}
}
