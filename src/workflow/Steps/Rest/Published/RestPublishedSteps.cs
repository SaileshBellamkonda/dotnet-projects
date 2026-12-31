// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Connections;
using GoldBull.Workflow.Steps.Rest.Internal;
using GoldBull.Workflow.Store;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Steps.Rest.Published;

/// <summary>Builds the step that answers every published step name of one worker.</summary>
internal static class RestPublishedSteps
{
	private const string NOT_REGISTERED = "The published step is not registered: its name and version address no operation of a published connector.";

	public static RestOperationStep Create(IServiceProvider provider, RestPublishedConnectors connectors, IWorkflowStore store, string prefix)
	{
		ILogger logger = Logger(provider);
		IConnectionSource source = provider.GetRequiredService<IConnectionSource>();
		return new RestOperationStep(
			new RestStepServices(
				source,
				provider.GetRequiredService<IConnectionHttpClientProvider>(),
				provider.GetRequiredService<IConnectionPager>(),
				provider.GetRequiredService<IConnectionRedactor>()),
			context => ResolveAsync(connectors, store, prefix, logger, context),
			(name, target, context) => RestPublishedConnection.GetAsync(source, logger, name, target, context));
	}

	public static ILogger Logger(IServiceProvider provider)
		=> (ILogger?)provider.GetService<ILogger<RestPublishedConnectors>>() ?? NullLogger.Instance;

	private static async ValueTask<RestStepTarget> ResolveAsync(
		RestPublishedConnectors connectors, IWorkflowStore store, string prefix, ILogger logger, StepRunContext context)
	{
		if (!RestPublishedName.TryParse(context.StepName ?? string.Empty, context.StepVersion, prefix, out RestPublishedName name))
		{
			throw new RestOperationException(NOT_REGISTERED);
		}

		RestPublishedVersion found = await connectors.LoadAsync(store, name.Connector, name.Version, context.CancellationToken).ConfigureAwait(false);
		if (found.Definition is not { } definition)
		{
			// A version without a definition always has a refusal.
			RestPublishedLog.VersionRefused(logger, name.Connector, name.Version, found.Refusal!);
			string message = string.Create(CultureInfo.InvariantCulture, $"The published connector '{name.Connector}' version {name.Version} cannot run: {found.Refusal}");
			throw new RestOperationException(message, name.Connector, name.Operation, null);
		}

		return definition.Operations.TryGetValue(name.Operation, out RestOperationDefinition? operation)
			? new RestStepTarget(definition.Name, definition.ConnectionType, name.Operation, operation)
			: throw new RestOperationException(NOT_REGISTERED);
	}
}
