// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Reflection;
using System.Security.Cryptography;

using GoldBull.Workflow.Steps.Rest.Internal;

namespace GoldBull.Workflow.Steps.Rest;

/// <summary>Registers REST connectors on a workflow worker.</summary>
public static class WorkflowStepsRestWorkerBuilderExtensions
{
	/// <summary>Adds a connector that the host builds in code.</summary>
	/// <param name="builder">The <see cref="IWorkflowWorkerBuilder"/> to add the connector to.</param>
	/// <param name="definition">The connector. It is copied, so a later change to its collections has no effect.</param>
	/// <returns>The builder.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> or <paramref name="definition"/> is <see langword="null"/>.</exception>
	/// <exception cref="RestConnectorDefinitionException">Thrown when the definition is refused, or the worker already has this name and version.</exception>
	public static IWorkflowWorkerBuilder AddRestConnector(this IWorkflowWorkerBuilder builder, RestConnectorDefinition definition)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(definition);

		// The document is written and read again: the worker keeps a copy that has passed every check a file passes.
		RestDefinitionRules.Check(definition);
		return Add(builder, definition.ToUtf8Bytes());
	}

	/// <summary>Adds a connector whose document is an embedded resource.</summary>
	/// <param name="builder">The <see cref="IWorkflowWorkerBuilder"/> to add the connector to.</param>
	/// <param name="assembly">The assembly that holds the document.</param>
	/// <param name="resourceName">The manifest name of the resource.</param>
	/// <returns>The builder.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> or <paramref name="assembly"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when <paramref name="resourceName"/> is <see langword="null"/> or whitespace.</exception>
	/// <exception cref="RestConnectorDefinitionException">Thrown when the resource is not there, the document is refused, or the worker already has this name and version.</exception>
	public static IWorkflowWorkerBuilder AddRestConnector(this IWorkflowWorkerBuilder builder, Assembly assembly, string resourceName)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(assembly);
		ArgumentException.ThrowIfNullOrWhiteSpace(resourceName);

		using Stream resource = assembly.GetManifestResourceStream(resourceName)
			?? throw new RestConnectorDefinitionException(null, null, $"the resource '{resourceName}' is not in the assembly '{assembly.GetName().Name}'.");
		return Add(builder, RestConnectorReader.ReadCapped(resource));
	}

	private static IWorkflowWorkerBuilder Add(IWorkflowWorkerBuilder builder, byte[] document)
	{
		RestConnectorDefinition definition = RestConnectorReader.Parse(document);
		if (builder.Services.Any(service => !service.IsKeyedService && service.ImplementationInstance is RestConnectorRegistration other
			&& ReferenceEquals(other.Builder, builder) && other.Definition.Name == definition.Name && other.Definition.Version == definition.Version))
		{
			throw new RestConnectorDefinitionException(null, null, $"the worker already has version {definition.Version} of the connector '{definition.Name}'.");
		}

		builder.Services.AddSingleton(new RestConnectorRegistration(builder, definition, Convert.ToHexStringLower(SHA256.HashData(document))));
		builder.Services.TryAddEnumerable(ServiceDescriptor.Singleton<IHostedService, RestConnectorStartupLog>());
		return builder;
	}
}
