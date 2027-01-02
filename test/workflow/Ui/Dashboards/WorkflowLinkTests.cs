// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.DataSources;

namespace GoldBull.Workflow.Ui.Dashboards;

/// <summary>Rows lead to the workflow screens, with every value encoded.</summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit needs a public type.")]
public sealed class WorkflowLinkTests
{
	private static CancellationToken Token => TestContext.Current.CancellationToken;

	[Fact]
	[Trait("Case", "TC-SOURCE-007")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ARowOfAHostileInstance_LinksToItsEncodedAddress()
	{
		const string ID = "a/b?c#<script> d:e";
		using FakeApi api = new FakeApi().Answer("/v1/api/orders/workflows", Queries.Page(Queries.Instance.Replace("o-1", ID, StringComparison.Ordinal)));

		DataResult result = await api.CreateSource().QueryAsync(Queries.Of("instances.list"), Token).ConfigureAwait(true);

		Assert.Equal("workflow/hubs/orders/instances/a/b%3Fc%23%3Cscript%3E%20d%3Ae?execution=e-1", Assert.Single(result.Rows).Link);
	}

	[Fact]
	[Trait("Case", "TC-SOURCE-007")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WithoutTheScreens_ARowHasNoLink()
	{
		using FakeApi api = new FakeApi().Answer("/v1/api/orders/workflows", Queries.Page(Queries.Instance));

		DataResult result = await api.CreateSource(screens: false).QueryAsync(Queries.Of("instances.list"), Token).ConfigureAwait(true);

		Assert.Null(Assert.Single(result.Rows).Link);
	}

	[Fact]
	[Trait("Case", "TC-SOURCE-007")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CountsAndWorkers_LinkToTheirScreens()
	{
		using FakeApi api = new FakeApi()
			.Answer("/v1/api/orders/workflows/counts", """{"countsByStatus":{"Failed":2},"total":2}""")
			.Answer("/v1/api/orders/workers", """[{"workerId":"w-1","heartbeatInterval":"00:00:10","registeredAt":"2026-03-10T09:00:00+00:00","lastHeartbeatAt":"2026-03-10T11:59:00+00:00","isStale":false,"definitions":[]}]""");
		GoldBull.DataSources.IDataSource source = api.CreateSource();

		Assert.Equal("workflow/hubs/orders/instances?status=Failed", Assert.Single((await source.QueryAsync(Queries.Of("instances.byStatus"), Token).ConfigureAwait(true)).Rows).Link);
		Assert.Equal("workflow/hubs/orders/workers", Assert.Single((await source.QueryAsync(Queries.Of("workers"), Token).ConfigureAwait(true)).Rows).Link);
	}
}
