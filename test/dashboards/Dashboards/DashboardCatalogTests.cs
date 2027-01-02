// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.Dashboards;

/// <summary>The cases of the catalog service over a store: validation, rules, versions, hiding and audit events.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DashboardCatalogTests
{
	private readonly InMemoryDashboardStore _store = new();
	private readonly SignedIn _signedIn = new();
	private readonly CapturingLogger _logger = new();
	private readonly FakeSource _source = new();
	private readonly DashboardPrincipal _ann = new("idp", "ann");
	private readonly DashboardPrincipal _bob = new("idp", "bob", ["ops"]);

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	private DashboardCatalog Catalog(IDashboardAuthorizer? authorizer = null, DashboardPrincipal? user = null)
	{
		_signedIn.User = user ?? _signedIn.User ?? _ann;

		return new(
			_store,
			authorizer ?? new DefaultDashboardAuthorizer(new DashboardOptions { ShareWithEveryoneRole = "publisher" }),
			_signedIn,
			new DefinitionValidator(),
			new DefinitionUpgrader(),
			[_source],
			_logger);
	}

	private DashboardCatalog As(DashboardPrincipal user) => Catalog(user: user);

	private async Task<Guid> CreateAsync()
		=> (await As(_ann).CreateAsync(Fixtures.Definition(Fixtures.Widget()), Token).ConfigureAwait(true)).Value!.Summary.Id;

	private static DashboardShare Role(string role, DashboardPermission permission) => new(DashboardPrincipalKind.Role, role, permission);

	private static DashboardShare Everyone() => new(DashboardPrincipalKind.Everyone, null, DashboardPermission.View);

	/// <summary>A created dashboard reads back as it was saved.</summary>
	[Fact]
	[Trait("Case", "TC-CATALOG-007")]
	public async Task Create_ThenGet_ReturnsTheSameDefinition()
	{
		DashboardDefinition definition = Fixtures.Definition(Fixtures.Widget());

		Guid id = (await As(_ann).CreateAsync(definition, Token)).Value!.Summary.Id;
		Dashboard read = (await As(_ann).GetAsync(id, Token)).Value!;

		Assert.Equal(DashboardDefinitionJson.Serialize(definition), DashboardDefinitionJson.Serialize(read.Definition));
		Assert.Equal("Orders", read.Summary.Name);
		Assert.True(read.Summary.IsOwner);
		Assert.Equal(1, read.Summary.Version);
		Assert.False(read.IsReadOnly);
		Assert.Single((await As(_ann).ListAsync(Token)).Value!);
	}

	/// <summary>A dashboard the user may not see answers as one that does not exist.</summary>
	[Fact]
	[Trait("Case", "TC-CATALOG-005")]
	public async Task HiddenAndMissing_AnswerAlike()
	{
		Guid id = await CreateAsync();

		foreach (Guid target in new[] { id, Guid.NewGuid() })
		{
			DashboardCatalog bob = As(_bob);

			Assert.Equal(DashboardStatus.NotFound, (await bob.GetAsync(target, Token)).Status);
			Assert.Equal(DashboardStatus.NotFound, (await bob.UpdateAsync(target, 1, Fixtures.Definition(), Token)).Status);
			Assert.Equal(DashboardStatus.NotFound, (await bob.CopyAsync(target, "Copy", Token)).Status);
			Assert.Equal(DashboardStatus.NotFound, (await bob.DeleteAsync(target, Token)).Status);
			Assert.Equal(DashboardStatus.NotFound, (await bob.GetSharesAsync(target, Token)).Status);
			Assert.Equal(DashboardStatus.NotFound, (await bob.SetSharesAsync(target, [], Token)).Status);
			Assert.Equal(DashboardStatus.NotFound, (await bob.SetPreferenceAsync(target, new(true, false), Token)).Status);
			Assert.Equal(DashboardStatus.NotFound, (await bob.ListRevisionsAsync(target, Token)).Status);
		}

		Assert.Empty((await As(_bob).ListAsync(Token)).Value!);
	}

	/// <summary>A save from an old version writes nothing.</summary>
	[Fact]
	[Trait("Case", "TC-CATALOG-006")]
	public async Task Update_FromAnOldVersion_IsAConflict()
	{
		Guid id = await CreateAsync();
		Assert.Equal(2, (await As(_ann).UpdateAsync(id, 1, Fixtures.Definition() with { Title = "Second" }, Token)).Value!.Summary.Version);
		int writes = _store.Writes;

		DashboardResult<Dashboard> stale = await As(_ann).UpdateAsync(id, 1, Fixtures.Definition() with { Title = "Third" }, Token);

		Assert.Equal(DashboardStatus.Conflict, stale.Status);
		Assert.Equal(writes, _store.Writes);
		Assert.Equal("Second", _store.Content(id).Name);
	}

	/// <summary>A copy is the copier's own and carries no shares.</summary>
	[Fact]
	[Trait("Case", "TC-CATALOG-008")]
	public async Task Copy_OfASharedDashboard_IsTheCopiersOwn()
	{
		Guid id = await CreateAsync();
		await As(_ann).SetSharesAsync(id, [Role("ops", DashboardPermission.View)], Token);

		Dashboard copy = (await As(_bob).CopyAsync(id, "Mine", Token)).Value!;

		Assert.NotEqual(id, copy.Summary.Id);
		Assert.True(copy.Summary.IsOwner);
		Assert.Equal("Mine", copy.Definition.Title);
		Assert.Empty((await As(_bob).GetSharesAsync(copy.Summary.Id, Token)).Value!);
	}

	/// <summary>An editor saves and cannot delete or share.</summary>
	[Fact]
	[Trait("Case", "TC-CATALOG-009")]
	public async Task Delete_IsTheOwnersOnly()
	{
		Guid id = await CreateAsync();
		await As(_ann).SetSharesAsync(id, [Role("ops", DashboardPermission.Edit)], Token);

		Assert.Equal(DashboardStatus.Ok, (await As(_bob).UpdateAsync(id, 1, Fixtures.Definition() with { Title = "Edited" }, Token)).Status);
		Assert.Equal(DashboardStatus.NotFound, (await As(_bob).DeleteAsync(id, Token)).Status);
		Assert.Equal(DashboardStatus.NotFound, (await As(_bob).SetSharesAsync(id, [], Token)).Status);
		Assert.Equal(DashboardStatus.Ok, (await As(_ann).DeleteAsync(id, Token)).Status);
		Assert.Equal(DashboardStatus.NotFound, (await As(_ann).GetAsync(id, Token)).Status);
	}

	/// <summary>Roles and everyone are stored; a single user and a malformed share are refused.</summary>
	[Fact]
	[Trait("Case", "TC-CATALOG-010")]
	public async Task Shares_AreRolesAndEveryone()
	{
		DashboardPrincipal publisher = new("idp", "ann", ["publisher"]);
		Guid id = await CreateAsync();
		DashboardShare[] shares = [Role("ops", DashboardPermission.Edit), Everyone()];

		Assert.Equal(DashboardStatus.Ok, (await As(publisher).SetSharesAsync(id, shares, Token)).Status);
		Assert.Equal(shares, (await As(publisher).GetSharesAsync(id, Token)).Value!);

		DashboardShare[][] refused =
		[
			[new(DashboardPrincipalKind.User, "bob", DashboardPermission.View)],
			[new(DashboardPrincipalKind.Role, " ", DashboardPermission.View)],
			[new(DashboardPrincipalKind.Everyone, "ops", DashboardPermission.View)],
			[Role("ops", DashboardPermission.View), Role("ops", DashboardPermission.Edit)],
			[.. Enumerable.Range(0, 51).Select(static index => Role($"r{index}", DashboardPermission.View))],
		];

		foreach (DashboardShare[] set in refused)
		{
			Assert.Equal(DashboardStatus.Invalid, (await As(publisher).SetSharesAsync(id, set, Token)).Status);
		}
	}

	/// <summary>Only the configured role adds or widens a share with everyone.</summary>
	[Fact]
	[Trait("Case", "TC-CATALOG-014")]
	public async Task ShareWithEveryone_NeedsTheRole()
	{
		DashboardPrincipal publisher = new("idp", "ann", ["publisher"]);
		Guid id = await CreateAsync();

		Assert.Equal(DashboardStatus.NotFound, (await As(_ann).SetSharesAsync(id, [Everyone()], Token)).Status);
		Assert.False((await As(_ann).GetAsync(id, Token)).Value!.CanShareWithEveryone);
		Assert.True((await As(publisher).GetAsync(id, Token)).Value!.CanShareWithEveryone);
		await As(publisher).SetSharesAsync(id, [Everyone()], Token);

		Assert.Equal(DashboardStatus.Ok, (await As(_ann).SetSharesAsync(id, [Everyone(), Role("ops", DashboardPermission.View)], Token)).Status);
		Assert.Equal(DashboardStatus.NotFound, (await As(_ann).SetSharesAsync(id, [Everyone() with { Permission = DashboardPermission.Edit }], Token)).Status);
	}

	/// <summary>Marking another default unmarks the first, for that user only.</summary>
	[Fact]
	[Trait("Case", "TC-CATALOG-011")]
	public async Task Default_IsOnePerUser()
	{
		Guid first = await CreateAsync();
		Guid second = await CreateAsync();
		await As(_ann).SetSharesAsync(first, [Role("ops", DashboardPermission.View)], Token);
		await As(_bob).SetPreferenceAsync(first, new(false, true), Token);

		await As(_ann).SetPreferenceAsync(first, new(true, true), Token);
		await As(_ann).SetPreferenceAsync(second, new(false, true), Token);

		Assert.Equal(second, Assert.Single((await As(_ann).ListAsync(Token)).Value!, static item => item.IsDefault).Id);
		Assert.True(Assert.Single((await As(_bob).ListAsync(Token)).Value!).IsDefault);
	}

	/// <summary>The newest revisions are kept and each has its author.</summary>
	[Fact]
	[Trait("Case", "TC-CATALOG-012")]
	public async Task Revisions_AreBoundedAndNamed()
	{
		Guid id = await CreateAsync();

		for (int version = 1; version <= 4; version++)
		{
			await As(_ann).UpdateAsync(id, version, Fixtures.Definition() with { Title = $"v{version + 1}" }, Token);
		}

		IReadOnlyList<DashboardRevision> revisions = (await As(_ann).ListRevisionsAsync(id, Token)).Value!;

		Assert.Equal([5L, 4L, 3L], revisions.Select(static revision => revision.Version));
		Assert.All(revisions, static revision => Assert.Equal("ann", revision.CreatedBy));
		Assert.Equal("v4", (await As(_ann).GetRevisionAsync(id, 4, Token)).Value!.Title);
	}

	/// <summary>Earlier states are for those who may edit.</summary>
	[Fact]
	[Trait("Case", "TC-CATALOG-018")]
	public async Task Revisions_AreHiddenFromViewers()
	{
		Guid id = await CreateAsync();
		await As(_ann).SetSharesAsync(id, [Role("ops", DashboardPermission.View)], Token);

		Assert.Equal(DashboardStatus.NotFound, (await As(_bob).ListRevisionsAsync(id, Token)).Status);
		Assert.Equal(DashboardStatus.NotFound, (await As(_bob).GetRevisionAsync(id, 1, Token)).Status);
		Assert.True((await As(_bob).GetAsync(id, Token)).Value!.IsReadOnly);
	}

	/// <summary>Without a sign-in nothing reaches the store.</summary>
	[Fact]
	[Trait("Case", "TC-CATALOG-013")]
	public async Task NoSignIn_DoesNothing()
	{
		DashboardCatalog catalog = Catalog();
		_signedIn.User = null;
		Guid id = Guid.NewGuid();

		DashboardStatus[] statuses =
		[
			(await catalog.ListAsync(Token)).Status,
			(await catalog.GetAsync(id, Token)).Status,
			(await catalog.CreateAsync(Fixtures.Definition(), Token)).Status,
			(await catalog.UpdateAsync(id, 1, Fixtures.Definition(), Token)).Status,
			(await catalog.CopyAsync(id, "c", Token)).Status,
			(await catalog.DeleteAsync(id, Token)).Status,
			(await catalog.GetSharesAsync(id, Token)).Status,
			(await catalog.SetSharesAsync(id, [], Token)).Status,
			(await catalog.SetPreferenceAsync(id, new(true, false), Token)).Status,
			(await catalog.ListRevisionsAsync(id, Token)).Status,
			(await catalog.GetRevisionAsync(id, 1, Token)).Status,
		];

		Assert.All(statuses, static status => Assert.Equal(DashboardStatus.SignInRequired, status));
		Assert.Equal(0, _store.Calls);
	}

	/// <summary>A save that breaks a limit or names what the source lacks writes nothing.</summary>
	[Fact]
	[Trait("Case", "TC-CATALOG-016")]
	public async Task InvalidDefinition_IsNeverStored()
	{
		Guid id = await CreateAsync();
		int writes = _store.Writes;
		DashboardDefinition[] invalid =
		[
			Fixtures.Definition() with { Title = string.Empty },
			Fixtures.Definition(Fixtures.Widget() with { Width = 13 }),
			Fixtures.Definition(Fixtures.Widget(dataset: "secrets")),
			Fixtures.Definition() with { SchemaVersion = 2 },
		];

		foreach (DashboardDefinition definition in invalid)
		{
			DashboardResult<Dashboard> created = await As(_ann).CreateAsync(definition, Token);
			Assert.Equal(DashboardStatus.Invalid, created.Status);
			Assert.NotEmpty(created.Errors);
			Assert.Equal(DashboardStatus.Invalid, (await As(_ann).UpdateAsync(id, 1, definition, Token)).Status);
		}

		Assert.Equal(writes, _store.Writes);
	}

	/// <summary>A stored definition is checked again when it is read.</summary>
	/// <param name="json">The stored text.</param>
	[Theory]
	[Trait("Case", "TC-CATALOG-015")]
	[InlineData("{")]
	[InlineData("""{"schemaVersion":1,"title":"T","widgets":[{"id":"w","kind":"stat","width":99}]}""")]
	public async Task StoredInvalidDefinition_IsRefusedOnLoad(string json)
	{
		Guid id = _store.Seed(_ann, json);

		DashboardResult<Dashboard> result = await As(_ann).GetAsync(id, Token);

		Assert.Equal(DashboardStatus.Invalid, result.Status);
		Assert.NotEmpty(result.Errors);
	}

	/// <summary>A dashboard of a later format opens read-only and is never rewritten.</summary>
	[Fact]
	[Trait("Case", "TC-ENGINE-009")]
	public async Task NewerStoredFormat_OpensReadOnlyAndStays()
	{
		const string NEWER = """{"schemaVersion":2,"title":"T","widgets":[]}""";
		Guid id = _store.Seed(_ann, NEWER, schemaVersion: 2);

		Assert.True((await As(_ann).GetAsync(id, Token)).Value!.IsReadOnly);
		Assert.Equal(DashboardStatus.Invalid, (await As(_ann).UpdateAsync(id, 1, Fixtures.Definition(), Token)).Status);
		Assert.Equal(DashboardStatus.Invalid, (await As(_ann).CopyAsync(id, "c", Token)).Status);
		Assert.Equal(NEWER, _store.Content(id).Definition);
	}

	/// <summary>An authorizer that fails grants nothing.</summary>
	[Fact]
	[Trait("Case", "TC-ENGINE-011")]
	public async Task ThrowingAuthorizer_Refuses()
	{
		Guid id = await CreateAsync();
		DashboardCatalog catalog = Catalog(new FixedAuthorizer(null));

		Assert.Equal(DashboardStatus.NotFound, (await catalog.GetAsync(id, Token)).Status);
		Assert.Equal(DashboardStatus.NotFound, (await catalog.CreateAsync(Fixtures.Definition(), Token)).Status);
		Assert.Empty((await catalog.ListAsync(Token)).Value!);
	}

	/// <summary>An authorizer can refuse, and cannot grant what the store refuses.</summary>
	[Fact]
	[Trait("Case", "TC-CATALOG-019")]
	public async Task PermissiveAuthorizer_DoesNotWidenTheStore()
	{
		Guid id = await CreateAsync();
		_signedIn.User = _bob;
		DashboardCatalog permissive = Catalog(new FixedAuthorizer(true));

		Assert.Equal(DashboardStatus.NotFound, (await permissive.GetAsync(id, Token)).Status);
		Assert.Equal(DashboardStatus.NotFound, (await permissive.UpdateAsync(id, 1, Fixtures.Definition(), Token)).Status);
		_signedIn.User = _ann;
		Assert.Equal(DashboardStatus.NotFound, (await Catalog(new FixedAuthorizer(false)).GetAsync(id, Token)).Status);
	}

	/// <summary>Create, share change and delete are logged without titles or content.</summary>
	[Fact]
	[Trait("Case", "TC-CATALOG-017")]
	public async Task CreateShareAndDelete_AreLogged()
	{
		Guid id = await CreateAsync();
		await As(_ann).SetSharesAsync(id, [Role("ops", DashboardPermission.View)], Token);
		await As(_ann).DeleteAsync(id, Token);

		Assert.Equal(3, _logger.Messages.Count);
		Assert.All(_logger.Messages, message =>
		{
			Assert.Contains(id.ToString(), message, StringComparison.Ordinal);
			Assert.Contains("ann", message, StringComparison.Ordinal);
			Assert.DoesNotContain("Orders", message, StringComparison.Ordinal);
		});
	}

	/// <summary>A viewer is not told who saved the dashboard, an editor is.</summary>
	[Theory]
	[Trait("Case", "TC-SECURITY-010")]
	[InlineData(false)]
	[InlineData(true)]
	public async Task EditorIdentity_IsOnlyForThoseWhoCanEdit(bool everyone)
	{
		Guid id = await CreateAsync();
		DashboardPrincipal pat = new("idp", "pat", ["ops"]);
		DashboardShare[] shares = everyone ? [Everyone()] : [Role("ops", DashboardPermission.View)];
		await _store.SetSharesAsync(_ann, id, shares, Token);

		DashboardSummary listed = Assert.Single((await As(_bob).ListAsync(Token)).Value!);
		DashboardSummary opened = (await As(_bob).GetAsync(id, Token)).Value!.Summary;

		Assert.Equal(string.Empty, listed.UpdatedBy);
		Assert.Equal(string.Empty, opened.UpdatedBy);
		Assert.Equal(DashboardStatus.NotFound, (await As(_bob).ListRevisionsAsync(id, Token)).Status);
		Assert.Equal(DashboardStatus.NotFound, (await As(_bob).GetRevisionAsync(id, 1, Token)).Status);
		Assert.Equal("ann", Assert.Single((await As(_ann).ListAsync(Token)).Value!).UpdatedBy);
		Assert.Equal("ann", (await As(_ann).GetAsync(id, Token)).Value!.Summary.UpdatedBy);

		await _store.SetSharesAsync(_ann, id, [Role("ops", DashboardPermission.Edit)], Token);

		Assert.Equal("ann", Assert.Single((await As(pat).ListAsync(Token)).Value!).UpdatedBy);
		Assert.Equal("ann", (await As(_bob).GetAsync(id, Token)).Value!.Summary.UpdatedBy);
	}

	/// <summary>Widgets of one source and scope cost a save one catalog read.</summary>
	[Fact]
	[Trait("Case", "TC-CATALOG-020")]
	public async Task Save_ReadsEachCatalogOnce()
	{
		DashboardWidget other = Fixtures.Widget("w3");
		DashboardDefinition definition = Fixtures.Definition(
			Fixtures.Widget(),
			Fixtures.Widget("w2"),
			other with { Data = other.Data! with { Scope = "hub" } });

		DashboardResult<Dashboard> created = await As(_ann).CreateAsync(definition, Token);

		Assert.Equal(DashboardStatus.Ok, created.Status);
		Assert.Equal([null, "hub"], _source.Scopes);
	}

	private sealed class SignedIn : IDashboardPrincipalProvider
	{
		public DashboardPrincipal? User { get; set; }

		public ValueTask<DashboardPrincipal?> GetPrincipalAsync(CancellationToken cancellationToken = default) => ValueTask.FromResult(User);
	}

	// Null makes it throw.
	private sealed class FixedAuthorizer(bool? answer) : IDashboardAuthorizer
	{
		public ValueTask<bool> IsAllowedAsync(DashboardPrincipal principal, DashboardAction action, DashboardAccess? access, CancellationToken cancellationToken = default)
			=> ValueTask.FromResult(answer ?? throw new InvalidOperationException("The rules are unavailable."));
	}

	private sealed class CapturingLogger : ILogger<DashboardCatalog>
	{
		public List<string> Messages { get; } = [];

		public IDisposable? BeginScope<TState>(TState state)
			where TState : notnull => null;

		public bool IsEnabled(LogLevel logLevel) => true;

		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
		{
			if (logLevel == LogLevel.Information)
			{
				Messages.Add(formatter(state, exception));
			}
		}
	}

	private sealed class FakeSource : IDataSource
	{
		public string Id => "workflow";

		public string DisplayName => "Workflow";

		public ValueTask<IReadOnlyList<DataScope>> ListScopesAsync(CancellationToken cancellationToken = default) => ValueTask.FromResult<IReadOnlyList<DataScope>>([]);

		public List<string?> Scopes { get; } = [];

		public ValueTask<DataCatalog> GetCatalogAsync(string? scope, CancellationToken cancellationToken = default)
		{
			Scopes.Add(scope);

			return ValueTask.FromResult(Fixtures.Catalog);
		}

		public ValueTask<DataResult> QueryAsync(DataQuery query, CancellationToken cancellationToken = default) => throw new NotSupportedException();
	}
}
