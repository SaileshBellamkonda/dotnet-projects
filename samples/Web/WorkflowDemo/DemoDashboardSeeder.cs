// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Claims;

using GoldBull.Dashboards;

namespace GoldBull.Web.WorkflowDemo;

/// <summary>Gives the demo's one user the starter dashboard of the workflow data source, once.</summary>
[SuppressMessage("Performance", "CA1812", Justification = "Created by the service provider.")]
internal sealed class DemoDashboardSeeder(IDashboardStore store, DefinitionValidator validator) : IHostedService
{
	// The template of the workflow data source, which the screens also offer under "Templates".
	private const string TEMPLATE = "templates/workflow-overview.json";

	// The user of the Development sign-in, by its subject claim and that claim's issuer.
	private static readonly DashboardPrincipal _developer = new(ClaimsIdentity.DefaultIssuer, "development");

	/// <inheritdoc/>
	public async Task StartAsync(CancellationToken cancellationToken)
	{
		DashboardResult<IReadOnlyList<DashboardSummary>> existing = await store.ListAsync(_developer, cancellationToken).ConfigureAwait(false);

		if (existing.Value is not { Count: 0 })
		{
			return;
		}

		string json = await ReadTemplateAsync(cancellationToken).ConfigureAwait(false);
		IReadOnlyList<string> problems = validator.Parse(json, out DashboardDefinition? definition);

		if (problems.Count > 0 || definition is null)
		{
			throw new InvalidOperationException($"The starter dashboard is not valid: {string.Join(" ", problems)}");
		}

		await store.CreateAsync(_developer, new DashboardContent(definition.Title, definition.Description, json, definition.SchemaVersion), cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

	private static async Task<string> ReadTemplateAsync(CancellationToken cancellationToken)
	{
		using Stream stream = typeof(WorkflowDashboardsServiceCollectionExtensions).Assembly.GetManifestResourceStream(TEMPLATE)
			?? throw new InvalidOperationException($"The template '{TEMPLATE}' is not in the assembly.");
		using StreamReader reader = new(stream);

		return await reader.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
	}
}
