// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using DurableTask.Core.Middleware;

using LLL.DurableTask.Worker.Builder;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.DTFx.Core;

/// <summary>
/// A hand-written <see cref="IDurableTaskWorkerBuilder"/> that records the activities registered on it instead of starting a worker, so a test can run the registered activity factories.
/// </summary>
/// <param name="services">The service collection the builder exposes.</param>
internal sealed class RecordingWorkerBuilder(IServiceCollection services) : IDurableTaskWorkerBuilder
{
	/// <inheritdoc/>
	public IServiceCollection Services { get; } = services;

	/// <inheritdoc/>
	public bool HasAllOrchestrations { get; set; }

	/// <inheritdoc/>
	public bool HasAllActivities { get; set; }

	/// <summary>Gets the activities registered so far, in order.</summary>
	public List<RegisteredActivity> Activities { get; } = [];

	/// <inheritdoc/>
	public DurableTaskWorkerBuilder AddActivity(Func<IServiceProvider, TaskActivity> factory, string name, string version)
	{
		Activities.Add(new RegisteredActivity(name, version, factory));
		return new DurableTaskWorkerBuilder(Services);
	}

	/// <inheritdoc/>
	public DurableTaskWorkerBuilder AddOrchestration(Func<IServiceProvider, TaskOrchestration> factory, string name, string version)
		=> throw new NotSupportedException();

	/// <inheritdoc/>
	public DurableTaskWorkerBuilder AddOrchestrationDispatcherMiddleware(Func<IServiceProvider, Func<DispatchMiddlewareContext, Func<Task>, Task>> middleware)
		=> throw new NotSupportedException();

	/// <inheritdoc/>
	public DurableTaskWorkerBuilder AddActivityDispatcherMiddleware(Func<IServiceProvider, Func<DispatchMiddlewareContext, Func<Task>, Task>> middleware)
		=> throw new NotSupportedException();

	/// <summary>
	/// One activity registration.
	/// </summary>
	/// <param name="Name">The registered activity name.</param>
	/// <param name="Version">The registered activity version.</param>
	/// <param name="Factory">The factory that builds the activity from the service provider.</param>
	internal sealed record RegisteredActivity(string Name, string Version, Func<IServiceProvider, TaskActivity> Factory);
}
