// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Steps.Rest.Published;

namespace GoldBull.Workflow.Steps.Rest;

/// <summary>Lets a workflow worker run the connectors published to its task hub.</summary>
public static class WorkflowStepsRestPublishedWorkerBuilderExtensions
{
	/// <summary>Lets the worker run, list and test the connectors published to its task hub.</summary>
	/// <param name="builder">The <see cref="IWorkflowWorkerBuilder"/> to add them to.</param>
	/// <param name="serviceKey">The key of a keyed worker, which has to be the worker's own. Its steps are then named <c>{serviceKey}/RestPublished/...</c>.</param>
	/// <returns>The builder.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">Thrown when <paramref name="serviceKey"/> is not the key of the worker, or the opt-in was added before.</exception>
	/// <exception cref="NotSupportedException">Thrown when the builder does not register steps by a name prefix.</exception>
	/// <remarks>
	/// <para>
	/// Each operation of a published connector runs as the step <c>RestPublished/{connector}/{operation}</c>, version <c>V{n}</c>, from the store of the worker, so a new version needs no restart. A retired version
	/// still runs and a blocked one does not. The host also needs <c>AddConnections</c>. A connection is used only when its <c>AllowedSteps</c> names the step and it sets both <c>Limits:AllowedMethods</c> and
	/// <c>Limits:AllowedPathPrefixes</c>.
	/// </para>
	/// <para>
	/// The worker also gets the workflow <see cref="WorkflowPublishedSteps.TEST_WORKFLOW_NAME"/>, and it does not start when its store cannot read connectors.
	/// </para>
	/// </remarks>
	public static IWorkflowWorkerBuilder AddRestPublishedConnectors(this IWorkflowWorkerBuilder builder, string? serviceKey = null)
	{
		ArgumentNullException.ThrowIfNull(builder);
		string? key = string.IsNullOrWhiteSpace(serviceKey) ? null : serviceKey;
		CheckWorkerKey(builder, key);

		string prefix = key is null ? WorkflowPublishedSteps.PREFIX : $"{key}/{WorkflowPublishedSteps.PREFIX}";
		RestPublishedConnectors connectors = new();
		RestPublishedCatalog catalog = new(connectors, prefix);

		// First, so that a builder without prefixes refuses the opt-in before anything is registered.
		builder.AddStepPrefix(prefix, (provider, workerKey) =>
		{
			SameKey(workerKey, key);
			return RestPublishedSteps.Create(provider, connectors, RestPublishedStartupCheck.Store(provider, workerKey), prefix);
		});
		builder.AddStepCatalogSource((provider, workerKey) =>
		{
			SameKey(workerKey, key);
			return new RestPublishedCatalogSource(catalog, RestPublishedStartupCheck.Store(provider, workerKey), RestPublishedSteps.Logger(provider));
		});
		builder.AddWorkflow(
			_ => new RestPublishedTestWorkflow(prefix),
			key is null ? WorkflowPublishedSteps.TEST_WORKFLOW_NAME : $"{key}/{WorkflowPublishedSteps.TEST_WORKFLOW_NAME}",
			WorkflowPublishedSteps.TEST_WORKFLOW_VERSION);
		builder.Services.AddSingleton<IHostedService>(provider => new RestPublishedStartupCheck(provider, key, provider.GetService<IServiceProviderIsService>()));
		return builder;
	}

	// AddWorkflowWorker registers its builder under the worker's key before it configures it.
	private static void CheckWorkerKey(IWorkflowWorkerBuilder builder, string? key)
	{
		ServiceDescriptor? worker = builder.Services.FirstOrDefault(service => service.ServiceType == typeof(WorkflowWorkerBuilder)
			&& ReferenceEquals(service.IsKeyedService ? service.KeyedImplementationInstance : service.ImplementationInstance, builder));
		if (worker is not null)
		{
			SameKey(worker.IsKeyedService ? worker.ServiceKey as string : null, key);
		}
	}

	// The key picks the store a step reads and the names a connection grants, so another hub's is never accepted.
	private static void SameKey(string? workerKey, string? key)
	{
		if (!string.Equals(workerKey, key, StringComparison.Ordinal))
		{
			throw new InvalidOperationException(
				$"AddRestPublishedConnectors was given the service key '{key}', but the service key of the worker is '{workerKey}'. Pass the worker's own key.");
		}
	}
}
