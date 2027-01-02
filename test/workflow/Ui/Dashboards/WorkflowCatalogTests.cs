// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.DataSources;

namespace GoldBull.Workflow.Ui.Dashboards;

/// <summary>What a user is offered: scopes and datasets, by the hub's features and the user's permissions.</summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit needs a public type.")]
public sealed class WorkflowCatalogTests
{
	private static CancellationToken Token => TestContext.Current.CancellationToken;

	[Fact]
	[Trait("Case", "TC-SOURCE-001")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AFullyGrantedUser_IsOfferedEveryDataset()
	{
		using FakeApi api = new FakeApi().Hub("orders");

		DataCatalog catalog = await api.CreateSource().GetCatalogAsync("orders", Token).ConfigureAwait(true);

		Assert.Equal(DataStatus.Ok, catalog.Status);
		Assert.Equal(["instances.byStatus", "instances.trend", "instances.list", "runs.recent", "workers"], catalog.Datasets.Select(static dataset => dataset.Id));
	}

	[Theory]
	[Trait("Case", "TC-SOURCE-001")]
	[InlineData(WorkflowApiFeatureNames.WORKFLOW_TREND, "instances.trend")]
	[InlineData(WorkflowApiFeatureNames.WORKFLOW_RUNS, "runs.recent")]
	[InlineData(WorkflowApiFeatureNames.WORKER_LIST, "workers")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ADataset_WithoutItsFeature_IsAbsent(string feature, string dataset)
	{
		ArgumentNullException.ThrowIfNull(dataset);
		using FakeApi api = new FakeApi().Hub("orders", features: FakeApi.AllFeatures.Where(name => name != feature));

		DataCatalog catalog = await api.CreateSource().GetCatalogAsync("orders", Token).ConfigureAwait(true);

		Assert.DoesNotContain(dataset, catalog.Datasets.Select(static item => item.Id));
		Assert.Equal(4, catalog.Datasets.Count);
	}

	[Theory]
	[Trait("Case", "TC-SOURCE-001")]
	[InlineData(WorkflowApiPolicyNames.WORKFLOWS_LIST, "workers")]
	[InlineData(WorkflowApiPolicyNames.WORKFLOWS_READ, "instances.byStatus instances.trend instances.list workers")]
	[InlineData(WorkflowApiPolicyNames.WORKERS_READ, "instances.byStatus instances.trend instances.list runs.recent")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ADataset_WithoutItsPermission_IsAbsent(string policy, string left)
	{
		ArgumentNullException.ThrowIfNull(left);
		using FakeApi api = new FakeApi().Hub("orders", policies: WorkflowApiPolicyNames.All.Where(name => name != policy));

		DataCatalog catalog = await api.CreateSource().GetCatalogAsync("orders", Token).ConfigureAwait(true);

		Assert.Equal(left.Split(' '), catalog.Datasets.Select(static item => item.Id));
	}

	[Fact]
	[Trait("Case", "TC-SOURCE-002")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheScopes_AreTheUsersHubs()
	{
		using FakeApi api = new FakeApi().Answer("/v1/api/hubs", """{"hubs":[{"name":"orders"},{"name":"billing"}]}""");

		IReadOnlyList<DataScope> scopes = await api.CreateSource().ListScopesAsync(Token).ConfigureAwait(true);

		Assert.Equal([new DataScope("orders", "orders"), new DataScope("billing", "billing")], scopes);
	}

	[Fact]
	[Trait("Case", "TC-SOURCE-002")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AUserWhoMayNotListHubs_IsOfferedTheConfiguredOne()
	{
		using FakeApi api = new FakeApi().Answer("/v1/api/hubs", "{}", HttpStatusCode.Forbidden);

		Assert.Equal([new DataScope("default", "default")], await api.CreateSource().ListScopesAsync(Token).ConfigureAwait(true));
	}

	[Fact]
	[Trait("Case", "TC-SOURCE-002")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WithoutAScope_TheConfiguredHubIsAsked()
	{
		using FakeApi api = new FakeApi().Hub("default");

		DataCatalog catalog = await api.CreateSource().GetCatalogAsync(null, Token).ConfigureAwait(true);

		Assert.Equal(DataStatus.Ok, catalog.Status);
		Assert.Equal(["/v1/api/default"], api.Requests);
	}

	[Fact]
	[Trait("Case", "TC-SOURCE-003")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ASignedOutUser_IsOfferedNothing_AndTheApiIsNotAsked()
	{
		using FakeApi api = new FakeApi().Hub("orders");
		IDataSource source = api.CreateSource(signedIn: false);

		Assert.Empty(await source.ListScopesAsync(Token).ConfigureAwait(true));
		Assert.Equal(DataStatus.SignInRequired, (await source.GetCatalogAsync("orders", Token).ConfigureAwait(true)).Status);
		Assert.Equal(DataStatus.SignInRequired, (await source.QueryAsync(Queries.Of("workers"), Token).ConfigureAwait(true)).Status);
		Assert.Empty(api.Requests);
	}

	[Fact]
	[Trait("Case", "TC-SOURCE-006")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task NoDataset_HasAPayloadField()
	{
		using FakeApi api = new FakeApi().Hub("orders");

		DataCatalog catalog = await api.CreateSource().GetCatalogAsync("orders", Token).ConfigureAwait(true);

		string[] forbidden = ["input", "output", "customStatus", "failure", "log", "history"];
		Assert.DoesNotContain(
			catalog.Datasets.SelectMany(static dataset => dataset.Fields),
			field => forbidden.Any(word => field.Name.Contains(word, StringComparison.OrdinalIgnoreCase)));
	}
}
