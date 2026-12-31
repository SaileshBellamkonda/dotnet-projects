// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;

using GoldBull.Workflow.Builder;
using GoldBull.Workflow.Steps.Connections.Internal;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace GoldBull.Workflow.Steps.Connections;

/// <summary>Adds the connection steps and the workflow that tests a connection to a worker.</summary>
public static class WorkflowStepsConnectionsWorkerBuilderExtensions
{
	/// <summary>Adds the step <c>Connections/Test</c>. The host registers the connections and their testers.</summary>
	/// <param name="builder">The worker.</param>
	/// <returns>The same builder for chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> is <see langword="null"/>.</exception>
	public static IWorkflowWorkerBuilder AddConnectionSteps(this IWorkflowWorkerBuilder builder)
	{
		ArgumentNullException.ThrowIfNull(builder);

		builder.Services.TryAddTransient<IConnectionSteps, ConnectionSteps>();
		return builder.AddAnnotatedStepsFromInterface<IConnectionSteps>();
	}

	/// <summary>Adds the workflow <c>Connections/TestWorkflow</c>, which calls the step of <see cref="AddConnectionSteps"/>.</summary>
	/// <param name="builder">The worker.</param>
	/// <returns>The same builder for chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>Whoever may start workflows may then test any connection that lists no <c>AllowedSteps</c>.</remarks>
	public static IWorkflowWorkerBuilder AddConnectionTestWorkflow(this IWorkflowWorkerBuilder builder)
	{
		ArgumentNullException.ThrowIfNull(builder);

		return builder.AddAnnotatedWorkflowsFrom(typeof(ConnectionTestWorkflow));
	}

	/// <summary>Adds the step <c>Connections/GetAzureOperation</c>. The host registers the connections.</summary>
	/// <param name="builder">The worker.</param>
	/// <returns>The same builder for chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>A connection serves the step only when its <c>AllowedSteps</c> names it.</remarks>
	public static IWorkflowWorkerBuilder AddAzureOperationSteps(this IWorkflowWorkerBuilder builder)
	{
		ArgumentNullException.ThrowIfNull(builder);

		builder.Services.TryAddTransient<IAzureOperationSteps>(static provider => new AzureOperationSteps(
			provider.GetRequiredService<IConnectionSource>(),
			provider.GetRequiredService<IConnectionHttpClientProvider>(),
			provider.GetRequiredService<IConnectionRedactor>(),
			provider.GetService<TimeProvider>() ?? TimeProvider.System,
			provider.GetService<IMeterFactory>()));
		return builder.AddAnnotatedStepsFromInterface<IAzureOperationSteps>();
	}

	/// <summary>Adds the workflow <c>Connections/AwaitAzureOperation</c>, which calls the step of <see cref="AddAzureOperationSteps"/>.</summary>
	/// <param name="builder">The worker.</param>
	/// <returns>The same builder for chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> is <see langword="null"/>.</exception>
	public static IWorkflowWorkerBuilder AddAzureOperationWorkflow(this IWorkflowWorkerBuilder builder)
	{
		ArgumentNullException.ThrowIfNull(builder);

		return builder.AddAnnotatedWorkflowsFrom(typeof(AwaitAzureOperationWorkflow));
	}
}
