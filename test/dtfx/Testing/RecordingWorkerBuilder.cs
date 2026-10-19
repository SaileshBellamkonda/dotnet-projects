// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using DurableTask.Core;
using DurableTask.Core.Middleware;

using LLL.DurableTask.Worker;
using LLL.DurableTask.Worker.Builder;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.DTFx.Testing;

/// <summary>
/// A hand-written <see cref="IDurableTaskWorkerBuilder"/> that records the activities registered on it instead of starting a worker, so a test can run the registered activity factories.
/// </summary>
/// <param name="services">The service collection the builder exposes.</param>
public sealed class RecordingWorkerBuilder(IServiceCollection services) : IDurableTaskWorkerBuilder
{
	private readonly List<RegisteredActivity> _activities = [];

	/// <inheritdoc/>
	public IServiceCollection Services { get; } = services;

	/// <inheritdoc/>
	public bool HasAllOrchestrations { get; set; }

	/// <inheritdoc/>
	public bool HasAllActivities { get; set; }

	/// <summary>
	/// Gets the activities registered so far, in order.
	/// </summary>
	/// <value>The recorded registrations.</value>
	public IReadOnlyList<RegisteredActivity> Activities => _activities;

	/// <inheritdoc/>
	public DurableTaskWorkerBuilder AddActivity(Func<IServiceProvider, TaskActivity> factory, string name, string version)
	{
		_activities.Add(new RegisteredActivity(name, version, factory));
		return new DurableTaskWorkerBuilder(Services);
	}

	/// <inheritdoc/>
	public DurableTaskWorkerBuilder AddOrchestration(Func<IServiceProvider, TaskOrchestration> factory, string name, string version)
		=> throw new NotSupportedException();

	/// <inheritdoc/>
	public DurableTaskWorkerBuilder AddOrchestrationDispatcherMiddleware(Func<IServiceProvider, Func<DispatchMiddlewareContext, Func<Task>, Task>> factory)
		=> throw new NotSupportedException();

	/// <inheritdoc/>
	public DurableTaskWorkerBuilder AddActivityDispatcherMiddleware(Func<IServiceProvider, Func<DispatchMiddlewareContext, Func<Task>, Task>> factory)
		=> throw new NotSupportedException();

	/// <summary>
	/// One activity registration.
	/// </summary>
	/// <param name="Name">The registered activity name.</param>
	/// <param name="Version">The registered activity version.</param>
	/// <param name="Factory">The factory that builds the activity from the service provider.</param>
	[SuppressMessage("Design", "CA1034:Nested types should not be visible", Justification = "The record exists only as an entry of this builder and is named through it.")]
	public sealed record RegisteredActivity(string Name, string Version, Func<IServiceProvider, TaskActivity> Factory);
}
