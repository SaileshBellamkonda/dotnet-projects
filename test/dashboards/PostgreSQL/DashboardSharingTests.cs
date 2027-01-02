// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Dashboards.PostgreSQL;

/// <summary>Shares, history, favourites and the default, as the store keeps them.</summary>
[Collection(nameof(DashboardDatabaseCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit needs a public type.")]
public sealed class DashboardSharingTests(DashboardDatabaseFixture fixture)
{
	private static CancellationToken Token => TestContext.Current.CancellationToken;

	[Fact]
	[Trait("Case", "TC-STORE-011")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task OnlyTheLastRevisions_AreKept_NewestFirst()
	{
		using StoreHost host = new(fixture.DataSource);
		Guid id = await host.CreateAsync(name: "v1").ConfigureAwait(true);
		for (int version = 1; version < 5; version++)
		{
			_ = await host.Store.UpdateAsync(StoreHost.Ann, id, version, StoreHost.Content(string.Create(CultureInfo.InvariantCulture, $"v{version + 1}")), Token).ConfigureAwait(true);
		}

		IReadOnlyList<DashboardRevision> revisions = (await host.Store.ListRevisionsAsync(StoreHost.Ann, id, Token).ConfigureAwait(true)).Value!;

		Assert.Equal([5L, 4L, 3L], revisions.Select(static revision => revision.Version));
		Assert.All(revisions, static revision => Assert.Equal("ann", revision.CreatedBy));
		Assert.Equal("v3", (await host.Store.GetRevisionAsync(StoreHost.Ann, id, 3, Token).ConfigureAwait(true)).Value!.Name);
		Assert.Equal(DashboardStatus.NotFound, (await host.Store.GetRevisionAsync(StoreHost.Ann, id, 2, Token).ConfigureAwait(true)).Status);
	}

	[Fact]
	[Trait("Case", "TC-STORE-012")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Shares_AreReplacedWhole()
	{
		using StoreHost host = new(fixture.DataSource);
		Guid id = await host.CreateAsync().ConfigureAwait(true);
		DashboardShare[] first = [new(DashboardPrincipalKind.Role, "ops", DashboardPermission.Edit), new(DashboardPrincipalKind.Everyone, null, DashboardPermission.View)];

		Assert.Equal(DashboardStatus.Ok, (await host.Store.SetSharesAsync(StoreHost.Ann, id, first, Token).ConfigureAwait(true)).Status);
		Assert.Equal(first.OrderBy(static share => share.Kind == DashboardPrincipalKind.Role), (await host.Store.GetSharesAsync(StoreHost.Ann, id, Token).ConfigureAwait(true)).Value);
		StoredDashboard seen = (await host.Store.GetAsync(StoreHost.Bob, id, Token).ConfigureAwait(true)).Value!;
		Assert.Equal((false, DashboardPermission.Edit), (seen.Summary.IsOwner, seen.Summary.Permission));

		_ = await host.Store.SetSharesAsync(StoreHost.Ann, id, [], Token).ConfigureAwait(true);

		Assert.Empty((await host.Store.GetSharesAsync(StoreHost.Ann, id, Token).ConfigureAwait(true)).Value!);
		Assert.Equal(DashboardStatus.NotFound, (await host.Store.GetAsync(StoreHost.Bob, id, Token).ConfigureAwait(true)).Status);
	}

	[Fact]
	[Trait("Case", "TC-STORE-012")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AShareWithAUser_GivesNoAccess()
	{
		using StoreHost host = new(fixture.DataSource);
		Guid id = await host.CreateAsync().ConfigureAwait(true);

		_ = await host.Store.SetSharesAsync(StoreHost.Ann, id, [new(DashboardPrincipalKind.User, "bob", DashboardPermission.Edit)], Token).ConfigureAwait(true);

		Assert.Equal(DashboardStatus.NotFound, (await host.Store.GetAsync(StoreHost.Bob, id, Token).ConfigureAwait(true)).Status);
	}

	[Fact]
	[Trait("Case", "TC-STORE-013")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task EachUser_HasTheirOwnMarks_AndOneDefault()
	{
		using StoreHost host = new(fixture.DataSource);
		Guid first = await host.CreateAsync(name: "a").ConfigureAwait(true);
		Guid second = await host.CreateAsync(name: "b").ConfigureAwait(true);
		_ = await host.Store.SetSharesAsync(StoreHost.Ann, first, [new(DashboardPrincipalKind.Everyone, null, DashboardPermission.View)], Token).ConfigureAwait(true);
		_ = await host.Store.SetPreferenceAsync(StoreHost.Bob, first, new(false, true), Token).ConfigureAwait(true);

		_ = await host.Store.SetPreferenceAsync(StoreHost.Ann, first, new(true, true), Token).ConfigureAwait(true);
		_ = await host.Store.SetPreferenceAsync(StoreHost.Ann, second, new(false, true), Token).ConfigureAwait(true);

		IReadOnlyList<DashboardSummary> mine = (await host.Store.ListAsync(StoreHost.Ann, Token).ConfigureAwait(true)).Value!;
		Assert.Equal([(first, true, false), (second, false, true)], mine.Select(static item => (item.Id, item.IsFavorite, item.IsDefault)));
		DashboardSummary theirs = Assert.Single((await host.Store.ListAsync(StoreHost.Bob, Token).ConfigureAwait(true)).Value!);
		Assert.Equal((false, true), (theirs.IsFavorite, theirs.IsDefault));
	}

	[Fact]
	[Trait("Case", "TC-STORE-013")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task DefaultsSetAtTheSameTime_LeaveOne()
	{
		using StoreHost host = new(fixture.DataSource);
		List<Guid> ids = [];
		for (int number = 0; number < 8; number++)
		{
			ids.Add(await host.CreateAsync().ConfigureAwait(true));
		}

		DashboardResult[] results = await Task.WhenAll(ids.Select(id => host.Store.SetPreferenceAsync(StoreHost.Ann, id, new(false, true), Token))).ConfigureAwait(true);

		Assert.All(results, static result => Assert.Equal(DashboardStatus.Ok, result.Status));
		_ = Assert.Single((await host.Store.ListAsync(StoreHost.Ann, Token).ConfigureAwait(true)).Value!, static item => item.IsDefault);
	}

	[Fact]
	[Trait("Case", "TC-STORE-014")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheOwner_IsTheIssuerAndTheSubject_AndAnAdministratorMayDoEverything()
	{
		using StoreHost host = new(fixture.DataSource);
		Guid id = await host.CreateAsync().ConfigureAwait(true);
		DashboardPrincipal namesake = new("https://other.example", "ann");

		Assert.Equal(DashboardStatus.NotFound, (await host.Store.GetAsync(namesake, id, Token).ConfigureAwait(true)).Status);
		StoredDashboard seen = (await host.Store.GetAsync(StoreHost.Administrator, id, Token).ConfigureAwait(true)).Value!;
		Assert.Equal((false, DashboardPermission.Edit), (seen.Summary.IsOwner, seen.Summary.Permission));
		Assert.Equal(DashboardStatus.Ok, (await host.Store.UpdateAsync(StoreHost.Administrator, id, 1, StoreHost.Content(), Token).ConfigureAwait(true)).Status);
		Assert.Equal(DashboardStatus.Ok, (await host.Store.SetSharesAsync(StoreHost.Administrator, id, [], Token).ConfigureAwait(true)).Status);
		Assert.Equal(DashboardStatus.Ok, (await host.Store.DeleteAsync(StoreHost.Administrator, id, Token).ConfigureAwait(true)).Status);
	}
}
