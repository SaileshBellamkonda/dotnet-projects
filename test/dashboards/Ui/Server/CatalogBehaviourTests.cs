// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Dashboards.Ui.Server.Tests;

/// <summary>What a catalog does, run against the in-process one and against the browser's one over the endpoints.</summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "Base class for public xUnit test classes; must be public so they can derive from it.")]
[System.Diagnostics.CodeAnalysis.SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public abstract class CatalogBehaviourTests : IAsyncLifetime
{
	private DashboardTestHost? _host;
	private readonly List<IAsyncDisposable> _scopes = [];

	private protected DashboardTestHost Host => _host!;

	private static CancellationToken Token => Xunit.TestContext.Current.CancellationToken;

	/// <inheritdoc/>
	public async ValueTask InitializeAsync() => _host = await DashboardTestHost.StartAsync().ConfigureAwait(true);

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		foreach (IAsyncDisposable scope in _scopes)
		{
			await scope.DisposeAsync().ConfigureAwait(true);
		}

		if (_host is not null)
		{
			await _host.DisposeAsync().ConfigureAwait(true);
		}

		GC.SuppressFinalize(this);
	}

	private protected abstract IDashboardCatalog CatalogOf(string user);

	private protected void Keep(IAsyncDisposable scope) => _scopes.Add(scope);

	[Fact]
	[Trait("Case", "TC-HOST-007")]
	public async Task Dashboard_ShouldBeCreatedReadChangedCopiedAndDeleted()
	{
		IDashboardCatalog ada = CatalogOf("ada");
		DashboardDefinition definition = new()
		{
			SchemaVersion = 1,
			Title = "Mine",
			Widgets = [new DashboardWidget { Id = "n", Kind = "text", Title = "Note" }],
		};

		Dashboard created = (await ada.CreateAsync(definition, Token).ConfigureAwait(true)).Value!;
		Guid id = created.Summary.Id;
		Dashboard read = (await ada.GetAsync(id, Token).ConfigureAwait(true)).Value!;
		DashboardResult<Dashboard> updated = await ada.UpdateAsync(id, read.Summary.Version, definition with { Title = "Changed" }, Token).ConfigureAwait(true);
		DashboardResult<Dashboard> stale = await ada.UpdateAsync(id, read.Summary.Version, definition, Token).ConfigureAwait(true);
		DashboardResult<Dashboard> invalid = await ada.UpdateAsync(id, read.Summary.Version, definition with { Title = "" }, Token).ConfigureAwait(true);
		DashboardResult<Dashboard> copy = await ada.CopyAsync(id, "Copy", Token).ConfigureAwait(true);

		Assert.Equal("Note", Assert.Single(read.Definition.Widgets).Title);
		Assert.Equal("Changed", updated.Value?.Summary.Name);
		Assert.Equal(DashboardStatus.Conflict, stale.Status);
		Assert.Equal(DashboardStatus.Invalid, invalid.Status);
		Assert.NotEmpty(invalid.Errors);
		Assert.Equal("Copy", copy.Value?.Definition.Title);
		Assert.Equal(2, (await ada.ListAsync(Token).ConfigureAwait(true)).Value?.Count);
		Assert.Equal(DashboardStatus.Ok, (await ada.DeleteAsync(id, Token).ConfigureAwait(true)).Status);
		Assert.Equal(DashboardStatus.NotFound, (await ada.GetAsync(id, Token).ConfigureAwait(true)).Status);
	}

	[Fact]
	[Trait("Case", "TC-HOST-007")]
	public async Task SharesPreferenceAndRevisions_ShouldBeKept()
	{
		IDashboardCatalog ada = CatalogOf("ada");
		Guid id = (await ada.CreateAsync(new DashboardDefinition { SchemaVersion = 1, Title = "First" }, Token).ConfigureAwait(true)).Value!.Summary.Id;
		await ada.UpdateAsync(id, 1, new DashboardDefinition { SchemaVersion = 1, Title = "Second" }, Token).ConfigureAwait(true);
		DashboardShare share = new(DashboardPrincipalKind.Role, "operators", DashboardPermission.View);

		Assert.Equal(DashboardStatus.Ok, (await ada.SetSharesAsync(id, [share], Token).ConfigureAwait(true)).Status);
		Assert.Equal(DashboardStatus.Ok, (await ada.SetPreferenceAsync(id, new DashboardPreference(true, false), Token).ConfigureAwait(true)).Status);

		Assert.Equal([share], (await ada.GetSharesAsync(id, Token).ConfigureAwait(true)).Value);
		Assert.True((await ada.GetAsync(id, Token).ConfigureAwait(true)).Value?.Summary.IsFavorite);
		IReadOnlyList<DashboardRevision> revisions = (await ada.ListRevisionsAsync(id, Token).ConfigureAwait(true)).Value!;
		Assert.NotEmpty(revisions);
		long oldest = revisions.Min(static revision => revision.Version);
		Assert.Equal("First", (await ada.GetRevisionAsync(id, oldest, Token).ConfigureAwait(true)).Value?.Title);
		Assert.Equal(DashboardStatus.NotFound, (await CatalogOf("eve").GetAsync(id, Token).ConfigureAwait(true)).Status);
	}
}
