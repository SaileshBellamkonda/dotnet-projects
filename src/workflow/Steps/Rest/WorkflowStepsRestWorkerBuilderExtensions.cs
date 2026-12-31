// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Reflection;
using System.Security.Cryptography;

using GoldBull.Connections;
using GoldBull.Workflow.Steps.Rest.Internal;
using GoldBull.Workflow.Store;

namespace GoldBull.Workflow.Steps.Rest;

/// <summary>Registers REST connectors on a workflow worker.</summary>
/// <remarks>Each operation is the step <c>Rest/{connector}/{operation}</c>, version <c>V{n}</c>, and runs through a named connection, so the host also needs <c>AddConnections</c>.</remarks>
public static class WorkflowStepsRestWorkerBuilderExtensions
{
	/// <summary>Adds a connector that the host builds in code.</summary>
	/// <param name="builder">The <see cref="IWorkflowWorkerBuilder"/> to add the connector to.</param>
	/// <param name="definition">The connector. It is copied, so a later change to its collections has no effect.</param>
	/// <param name="serviceKey">The key of a keyed worker, whose steps are then named <c>{serviceKey}/Rest/...</c>.</param>
	/// <returns>The builder.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> or <paramref name="definition"/> is <see langword="null"/>.</exception>
	/// <exception cref="RestConnectorDefinitionException">Thrown when the definition is refused, the worker already has this name and version, or its steps do not fit into the step catalogue.</exception>
	public static IWorkflowWorkerBuilder AddRestConnector(this IWorkflowWorkerBuilder builder, RestConnectorDefinition definition, string? serviceKey = null)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(definition);

		// The document is written and read again: the worker keeps a copy that has passed every check a file passes.
		RestDefinitionRules.Check(definition);
		return Add(builder, definition.ToUtf8Bytes(), serviceKey);
	}

	/// <summary>Adds a connector whose document is an embedded resource.</summary>
	/// <param name="builder">The <see cref="IWorkflowWorkerBuilder"/> to add the connector to.</param>
	/// <param name="assembly">The assembly that holds the document.</param>
	/// <param name="resourceName">The manifest name of the resource.</param>
	/// <param name="serviceKey">The key of a keyed worker, whose steps are then named <c>{serviceKey}/Rest/...</c>.</param>
	/// <returns>The builder.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> or <paramref name="assembly"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when <paramref name="resourceName"/> is <see langword="null"/> or whitespace.</exception>
	/// <exception cref="RestConnectorDefinitionException">Thrown when the resource is not there, the document is refused, the worker already has this name and version, or its steps do not fit into the step catalogue.</exception>
	public static IWorkflowWorkerBuilder AddRestConnector(this IWorkflowWorkerBuilder builder, Assembly assembly, string resourceName, string? serviceKey = null)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(assembly);
		ArgumentException.ThrowIfNullOrWhiteSpace(resourceName);

		using Stream resource = assembly.GetManifestResourceStream(resourceName)
			?? throw new RestConnectorDefinitionException(null, null, $"the resource '{resourceName}' is not in the assembly '{assembly.GetName().Name}'.");
		return Add(builder, RestConnectorReader.ReadCapped(resource), serviceKey);
	}

	private static IWorkflowWorkerBuilder Add(IWorkflowWorkerBuilder builder, byte[] document, string? serviceKey)
	{
		RestConnectorDefinition definition = RestConnectorReader.Parse(document);
		string? key = string.IsNullOrWhiteSpace(serviceKey) ? null : serviceKey;
		// The filter keeps only descriptors that hold a registration.
		List<RestConnectorRegistration> registered = [.. builder.Services
			.Where(service => !service.IsKeyedService && service.ImplementationInstance is RestConnectorRegistration other && ReferenceEquals(other.Builder, builder))
			.Select(service => (RestConnectorRegistration)service.ImplementationInstance!)];
		if (registered.Exists(other => other.ServiceKey == key && other.Definition.Name == definition.Name && other.Definition.Version == definition.Version))
		{
			throw new RestConnectorDefinitionException(null, null, $"the worker already has version {definition.Version} of the connector '{definition.Name}'.");
		}

		// Everything is checked before anything is registered, so a refused connector leaves no step behind.
		List<WorkflowStepDescriptor> steps = RestStepCatalog.Describe(definition, key, registered);
		foreach ((string name, RestOperationDefinition operation) in definition.Operations)
		{
			RestStepTarget target = new(definition.Name, definition.ConnectionType, name, operation);
			WorkflowStepDescriptor step = steps.Single(descriptor => descriptor.Name == RestStepCatalog.StepName(key, definition.Name, name));
			builder.AddStep(
				provider => new RestOperationStep(
					new RestStepServices(
						provider.GetRequiredService<IConnectionSource>(),
						provider.GetRequiredService<IConnectionHttpClientProvider>(),
						provider.GetRequiredService<IConnectionPager>(),
						provider.GetRequiredService<IConnectionRedactor>()),
					_ => ValueTask.FromResult(target)),
				step.Name,
				step.Version,
				owner: $"the REST connector '{definition.Name}'");
			builder.DescribeStep(step);
		}

		string hash = Convert.ToHexStringLower(SHA256.HashData(document));
		builder.Services.AddSingleton(new RestConnectorRegistration(builder, definition, hash, key, steps.Count, steps.Sum(RestStepCatalog.SchemaBytes)));
		builder.Services.TryAddEnumerable(ServiceDescriptor.Singleton<IHostedService, RestConnectorStartupLog>());
		return builder;
	}
}
