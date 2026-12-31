// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

using Microsoft.Extensions.Hosting;

namespace GoldBull.Dashboards.PostgreSQL;

/// <summary>The store over the routines: what it answers and when the host refuses to start.</summary>
[Collection(nameof(DashboardDatabaseCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit needs a public type.")]
public sealed class PostgreSqlDashboardStoreTests(DashboardDatabaseFixture fixture)
{
	private static CancellationToken Token => TestContext.Current.CancellationToken;

	[Fact]
	[Trait("Case", "TC-STORE-004")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ACreatedDashboard_IsReadBack_AndAStrangerFindsNothing()
	{
		using StoreHost host = new(fixture.DataSource);
		DashboardContent content = StoreHost.Content(definition: """{"widgets":[{"title":"Runs","id":"w1"}],"name":"Board"}""");

		DashboardResult<StoredDashboard> created = await host.Store.CreateAsync(StoreHost.Ann, content, Token).ConfigureAwait(true);
		Guid id = created.Value!.Summary.Id;
		StoredDashboard read = (await host.Store.GetAsync(StoreHost.Ann, id, Token).ConfigureAwait(true)).Value!;

		Assert.Equal((1L, true, DashboardPermission.Edit, "ann"), (read.Summary.Version, read.Summary.IsOwner, read.Summary.Permission, read.Summary.UpdatedBy));
		Assert.Equal((content.Name, content.Description, 1), (read.Content.Name, read.Content.Description, read.Content.SchemaVersion));
		Assert.True(JsonNode.DeepEquals(JsonNode.Parse(content.Definition), JsonNode.Parse(read.Content.Definition)));
		Assert.InRange(read.Summary.UpdatedAt, DateTimeOffset.UtcNow.AddHours(-1), DateTimeOffset.UtcNow.AddHours(1));
		Assert.Equal(id, Assert.Single((await host.Store.ListAsync(StoreHost.Ann, Token).ConfigureAwait(true)).Value!).Id);
		Assert.Empty((await host.Store.ListAsync(StoreHost.Bob, Token).ConfigureAwait(true)).Value!);
		Assert.Equal(DashboardStatus.NotFound, (await host.Store.GetAsync(StoreHost.Bob, id, Token).ConfigureAwait(true)).Status);
		Assert.Equal(DashboardStatus.NotFound, (await host.Store.UpdateAsync(StoreHost.Bob, id, 1, content, Token).ConfigureAwait(true)).Status);
		Assert.Equal(DashboardStatus.NotFound, (await host.Store.DeleteAsync(StoreHost.Bob, id, Token).ConfigureAwait(true)).Status);
		Assert.Equal(DashboardStatus.NotFound, (await host.Store.GetSharesAsync(StoreHost.Bob, id, Token).ConfigureAwait(true)).Status);
		Assert.Equal(DashboardStatus.NotFound, (await host.Store.SetSharesAsync(StoreHost.Bob, id, [], Token).ConfigureAwait(true)).Status);
		Assert.Equal(DashboardStatus.NotFound, (await host.Store.SetPreferenceAsync(StoreHost.Bob, id, new(true, true), Token).ConfigureAwait(true)).Status);
		Assert.Equal(DashboardStatus.NotFound, (await host.Store.ListRevisionsAsync(StoreHost.Bob, id, Token).ConfigureAwait(true)).Status);
		Assert.Equal(DashboardStatus.NotFound, (await host.Store.GetRevisionAsync(StoreHost.Bob, id, 1, Token).ConfigureAwait(true)).Status);
	}

	[Fact]
	[Trait("Case", "TC-STORE-006")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AStaleUpdate_Conflicts_AndWritesNothing()
	{
		using StoreHost host = new(fixture.DataSource);
		Guid id = await host.CreateAsync().ConfigureAwait(true);

		StoredDashboard saved = (await host.Store.UpdateAsync(StoreHost.Ann, id, 1, StoreHost.Content("Second"), Token).ConfigureAwait(true)).Value!;
		DashboardResult<StoredDashboard> stale = await host.Store.UpdateAsync(StoreHost.Ann, id, 1, StoreHost.Content("Third"), Token).ConfigureAwait(true);

		Assert.Equal((2L, "Second"), (saved.Summary.Version, saved.Summary.Name));
		Assert.Equal(DashboardStatus.Conflict, stale.Status);
		Assert.Equal("Second", (await host.Store.GetAsync(StoreHost.Ann, id, Token).ConfigureAwait(true)).Value!.Content.Name);
	}

	[Theory]
	[Trait("Case", "TC-STORE-003")]
	[InlineData("", "{}")]
	[InlineData("Board", "[]")]
	[InlineData("Board", "not json")]
	[InlineData("Board", "{\"text\":\"\\u0000\"}")]
	[InlineData("Bo\0ard", "{}")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WhatTheDatabaseRefuses_IsReportedAsInvalid(string name, string definition)
	{
		using StoreHost host = new(fixture.DataSource);

		DashboardResult<StoredDashboard> result = await host.Store.CreateAsync(StoreHost.Ann, StoreHost.Content(name, definition), Token).ConfigureAwait(true);

		Assert.Equal(DashboardStatus.Invalid, result.Status);
		Assert.NotEmpty(result.Errors);
	}

	[Fact]
	[Trait("Case", "TC-STORE-007")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ADeletedDashboard_IsNotFound()
	{
		using StoreHost host = new(fixture.DataSource);
		Guid id = await host.CreateAsync().ConfigureAwait(true);

		Assert.Equal(DashboardStatus.Ok, (await host.Store.DeleteAsync(StoreHost.Ann, id, Token).ConfigureAwait(true)).Status);

		Assert.Equal(DashboardStatus.NotFound, (await host.Store.GetAsync(StoreHost.Ann, id, Token).ConfigureAwait(true)).Status);
		Assert.Empty((await host.Store.ListAsync(StoreHost.Ann, Token).ConfigureAwait(true)).Value!);
	}

	[Fact]
	[Trait("Case", "TC-STORE-008")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AnotherTenant_DoesNotSeeTheDashboard()
	{
		using StoreHost first = new(fixture.DataSource);
		using StoreHost second = new(fixture.DataSource);
		Guid id = await first.CreateAsync().ConfigureAwait(true);

		Assert.Empty((await second.Store.ListAsync(StoreHost.Ann, Token).ConfigureAwait(true)).Value!);
		Assert.Equal(DashboardStatus.NotFound, (await second.Store.GetAsync(StoreHost.Administrator, id, Token).ConfigureAwait(true)).Status);
	}

	[Fact]
	[Trait("Case", "TC-STORE-010")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task OnADatabaseWithoutTheScripts_TheHostDoesNotStart_AndNamesThem()
	{
		using NpgsqlDataSource database = await fixture.CreateEmptyDatabaseAsync().ConfigureAwait(true);
		await SchemaScripts.RunAsync(database, "core").ConfigureAwait(true);

		InvalidOperationException exception = await Assert.ThrowsAsync<InvalidOperationException>(() => StartAsync(database)).ConfigureAwait(true);

		Assert.Contains("database/postgresql/dashboards", exception.Message, StringComparison.Ordinal);
		Assert.Contains("requires version 1", exception.Message, StringComparison.Ordinal);
	}

	[Fact]
	[Trait("Case", "TC-STORE-010")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task OnADeployedDatabase_TheHostStarts()
		=> await StartAsync(fixture.DataSource).ConfigureAwait(true);

	private static async Task StartAsync(NpgsqlDataSource dataSource)
	{
		HostApplicationBuilder builder = Host.CreateEmptyApplicationBuilder(new());
		_ = builder.Services.AddSingleton(dataSource).AddPostgreSqlDashboardStore(static options => options.Tenant = "start");
		using IHost host = builder.Build();
		await host.StartAsync(Token).ConfigureAwait(false);
		await host.StopAsync(Token).ConfigureAwait(false);
	}
}
