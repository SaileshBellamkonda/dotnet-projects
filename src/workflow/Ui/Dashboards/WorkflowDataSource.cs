// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.DataSources;

using Microsoft.AspNetCore.Components.Authorization;

namespace GoldBull.Workflow.Ui.Dashboards;

/// <summary>
/// The workflow data of one user. A scope is a task hub. It never reads or changes the hub that the screens have selected.
/// </summary>
/// <param name="client">The client that carries the user's credential.</param>
/// <param name="authentication">Says whether a user is signed in; nobody else is read for.</param>
/// <param name="time">Says when data was read.</param>
/// <param name="services">Gives the addresses of the workflow screens, where the host has them.</param>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the service provider.")]
internal sealed class WorkflowDataSource(IWorkflowApiClient client, AuthenticationStateProvider authentication, TimeProvider time, IServiceProvider services) : IDataSource
{
	public const string ID = "workflow";

	private const int MAXIMUM_HUB_NAME = 255;

	private readonly WorkflowUiUrls? _urls = services.GetService(typeof(WorkflowUiUrls)) as WorkflowUiUrls;

	public string Id => ID;

	public string DisplayName => "Workflows";

	public async ValueTask<IReadOnlyList<DataScope>> ListScopesAsync(CancellationToken cancellationToken = default)
	{
		if (!await IsSignedInAsync(cancellationToken).ConfigureAwait(false))
		{
			return [];
		}

		(DataStatus status, IReadOnlyList<string> hubs) = await ListHubsAsync(cancellationToken).ConfigureAwait(false);

		// A user who may not list the hubs can still use the one the host names.
		if (status == DataStatus.Forbidden && _urls is { DefaultTaskHub.Length: > 0 })
		{
			hubs = [_urls.DefaultTaskHub];
		}

		return [.. hubs.Select(static hub => new DataScope(hub, hub))];
	}

	public async ValueTask<DataCatalog> GetCatalogAsync(string? scope, CancellationToken cancellationToken = default)
	{
		if (!await IsSignedInAsync(cancellationToken).ConfigureAwait(false))
		{
			return new() { Status = DataStatus.SignInRequired };
		}

		(DataStatus status, string hub) = await HubAsync(scope, cancellationToken).ConfigureAwait(false);
		if (status != DataStatus.Ok)
		{
			return new() { Status = status };
		}

		ApiRead<EntrypointResponse> read = await WorkflowResultStatus.ReadAsync(
			() => client.GetEntrypointAsync(hub, cancellationToken), cancellationToken).ConfigureAwait(false);
		if (read.Content is not { } entrypoint)
		{
			return new() { Status = read.Status };
		}

		IReadOnlyList<DatasetDescriptor> datasets = WorkflowDatasets.For(entrypoint);

		return new() { Datasets = datasets, Templates = WorkflowTemplates.For(datasets) };
	}

	public async ValueTask<DataResult> QueryAsync(DataQuery query, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(query);

		if (!await IsSignedInAsync(cancellationToken).ConfigureAwait(false))
		{
			return DataResult.Failure(DataStatus.SignInRequired, time.GetUtcNow());
		}

		if (WorkflowDatasets.Find(query.Dataset) is not { } dataset)
		{
			return DataResult.Failure(DataStatus.NotFound, time.GetUtcNow());
		}

		if (!WorkflowQueries.IsDeclared(query, dataset))
		{
			return DataResult.Failure(DataStatus.Failed, time.GetUtcNow());
		}

		(DataStatus status, string hub) = await HubAsync(query.Scope, cancellationToken).ConfigureAwait(false);

		return status == DataStatus.Ok
			? await new WorkflowQueries(client, new WorkflowLinks(_urls), time).RunAsync(hub, query, dataset, cancellationToken).ConfigureAwait(false)
			: DataResult.Failure(status, time.GetUtcNow());
	}

	// A scope comes from a stored definition: only what can be one segment of an address goes on.
	private static bool IsHubName(string name)
		=> name is { Length: > 0 and <= MAXIMUM_HUB_NAME }
			&& name is not ("." or "..")
			&& !name.Any(static character => character is '/' or '\\' || char.IsControl(character));

	private async ValueTask<bool> IsSignedInAsync(CancellationToken cancellationToken)
	{
		AuthenticationState state = await authentication.GetAuthenticationStateAsync().WaitAsync(cancellationToken).ConfigureAwait(false);

		return state.User.Identity?.IsAuthenticated == true;
	}

	private async Task<(DataStatus Status, string Hub)> HubAsync(string? scope, CancellationToken cancellationToken)
	{
		if (scope is null && _urls is { DefaultTaskHub.Length: > 0 })
		{
			scope = _urls.DefaultTaskHub;
		}

		if (scope is null)
		{
			(DataStatus status, IReadOnlyList<string> hubs) = await ListHubsAsync(cancellationToken).ConfigureAwait(false);
			if (hubs.Count == 0)
			{
				return (status == DataStatus.Ok ? DataStatus.NotFound : status, string.Empty);
			}

			scope = hubs[0];
		}

		return IsHubName(scope) ? (DataStatus.Ok, scope) : (DataStatus.NotFound, string.Empty);
	}

	private async Task<(DataStatus Status, IReadOnlyList<string> Hubs)> ListHubsAsync(CancellationToken cancellationToken)
	{
		ApiRead<HubListResponse> read = await WorkflowResultStatus.ReadAsync(
			() => client.ListHubsAsync(cancellationToken), cancellationToken).ConfigureAwait(false);

		return (read.Status, read.Content is { } list ? [.. list.Hubs.Select(static hub => hub.Name).Where(IsHubName)] : []);
	}
}
