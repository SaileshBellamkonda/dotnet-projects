// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Security.Claims;

using GoldBull.Dashboards;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Web.WorkflowDemo;

/// <summary>The dashboards of the screens' app.</summary>
[Trait("Category", "Docker")]
[Collection(DemoCollection.NAME)]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DemoDashboardTests(DemoFixture fixture)
{
	[Fact]
	[Trait("Case", "TC-HOST-008")]
	public async Task TheStarterDashboard_IsStoredAndValid()
	{
		using HttpClient client = new() { BaseAddress = fixture.Demo.UiAddress };

		using HttpResponseMessage response = await client.GetAsync(new Uri("dashboards", UriKind.Relative), TestContext.Current.CancellationToken);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);

		IDashboardStore store = fixture.Demo.Ui.Services.GetRequiredService<IDashboardStore>();
		DashboardPrincipal developer = new(ClaimsIdentity.DefaultIssuer, "development");
		DashboardSummary seeded = Assert.Single((await store.ListAsync(developer, TestContext.Current.CancellationToken)).Value!);
		StoredDashboard stored = (await store.GetAsync(developer, seeded.Id, TestContext.Current.CancellationToken)).Value!;
		IReadOnlyList<string> problems = new DefinitionValidator().Parse(stored.Content.Definition, out DashboardDefinition? definition);

		Assert.Empty(problems);
		Assert.Equal("Workflow overview", seeded.Name);
		Assert.NotEmpty(definition!.Widgets);
	}
}
