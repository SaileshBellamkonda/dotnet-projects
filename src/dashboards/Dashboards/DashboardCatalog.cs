// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Dashboards;

/// <summary>
/// The catalog over a store: it takes the user from the sign-in, asks the authorizer, checks every definition on the way
/// in and out and logs what changes who sees what. The store keeps its own checks, so the authorizer can only narrow.
/// </summary>
public sealed partial class DashboardCatalog : IDashboardCatalog
{
	private const int MAXIMUM_SHARES = 50;
	private const int MAXIMUM_PRINCIPAL = 256;

	private readonly IDashboardStore _store;
	private readonly IDashboardAuthorizer _authorizer;
	private readonly IDashboardPrincipalProvider _principals;
	private readonly DefinitionValidator _validator;
	private readonly DefinitionUpgrader _upgrader;
	private readonly IReadOnlyList<IDataSource> _dataSources;
	private readonly ILogger<DashboardCatalog>? _logger;

	/// <summary>Initializes a new instance of the <see cref="DashboardCatalog"/> class.</summary>
	/// <param name="store">The store.</param>
	/// <param name="authorizer">Decides what the user may do.</param>
	/// <param name="principals">Says who is signed in.</param>
	/// <param name="validator">Checks definitions.</param>
	/// <param name="upgrader">Upgrades older formats.</param>
	/// <param name="dataSources">The data sources of the user, where this host has them; a save is checked against them.</param>
	/// <param name="logger">Receives the audit events.</param>
	/// <exception cref="ArgumentNullException">Thrown when a required argument is <see langword="null"/>.</exception>
	public DashboardCatalog(IDashboardStore store, IDashboardAuthorizer authorizer, IDashboardPrincipalProvider principals, DefinitionValidator validator, DefinitionUpgrader upgrader, IEnumerable<IDataSource>? dataSources = null, ILogger<DashboardCatalog>? logger = null)
	{
		ArgumentNullException.ThrowIfNull(store);
		ArgumentNullException.ThrowIfNull(authorizer);
		ArgumentNullException.ThrowIfNull(principals);
		ArgumentNullException.ThrowIfNull(validator);
		ArgumentNullException.ThrowIfNull(upgrader);
		_store = store;
		_authorizer = authorizer;
		_principals = principals;
		_validator = validator;
		_upgrader = upgrader;
		_dataSources = [.. dataSources ?? []];
		_logger = logger;
	}

	/// <inheritdoc/>
	public async Task<DashboardResult<IReadOnlyList<DashboardSummary>>> ListAsync(CancellationToken cancellationToken = default)
	{
		if (await _principals.GetPrincipalAsync(cancellationToken).ConfigureAwait(false) is not { } user)
		{
			return DashboardResult<IReadOnlyList<DashboardSummary>>.Failure(DashboardStatus.SignInRequired);
		}

		DashboardResult<IReadOnlyList<DashboardSummary>> stored = await _store.ListAsync(user, cancellationToken).ConfigureAwait(false);

		if (stored.Value is null)
		{
			return stored;
		}

		List<DashboardSummary> visible = [];

		foreach (DashboardSummary summary in stored.Value)
		{
			if (await MayAsync(user, DashboardAction.View, AccessOf(summary), cancellationToken).ConfigureAwait(false))
			{
				visible.Add(await MayAsync(user, DashboardAction.Edit, AccessOf(summary), cancellationToken).ConfigureAwait(false) ? summary : WithoutEditor(summary));
			}
		}

		return DashboardResult<IReadOnlyList<DashboardSummary>>.Ok(visible);
	}

	/// <inheritdoc/>
	public async Task<DashboardResult<Dashboard>> GetAsync(Guid id, CancellationToken cancellationToken = default)
	{
		if (await _principals.GetPrincipalAsync(cancellationToken).ConfigureAwait(false) is not { } user)
		{
			return DashboardResult<Dashboard>.Failure(DashboardStatus.SignInRequired);
		}

		DashboardResult<StoredDashboard> stored = await ReadAsync(user, id, DashboardAction.View, cancellationToken).ConfigureAwait(false);

		return stored.Value is null
			? DashboardResult<Dashboard>.Failure(stored.Status, stored.Errors)
			: await OpenAsync(user, stored.Value, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async Task<DashboardResult<Dashboard>> CreateAsync(DashboardDefinition definition, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(definition);

		if (await _principals.GetPrincipalAsync(cancellationToken).ConfigureAwait(false) is not { } user)
		{
			return DashboardResult<Dashboard>.Failure(DashboardStatus.SignInRequired);
		}

		if (!await MayAsync(user, DashboardAction.Create, access: null, cancellationToken).ConfigureAwait(false))
		{
			return DashboardResult<Dashboard>.Failure(DashboardStatus.NotFound);
		}

		IReadOnlyList<string> problems = await CheckForSaveAsync(definition, cancellationToken).ConfigureAwait(false);

		return problems.Count > 0
			? DashboardResult<Dashboard>.Failure(DashboardStatus.Invalid, problems)
			: await InsertAsync(user, definition, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async Task<DashboardResult<Dashboard>> UpdateAsync(Guid id, long expectedVersion, DashboardDefinition definition, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(definition);

		if (await _principals.GetPrincipalAsync(cancellationToken).ConfigureAwait(false) is not { } user)
		{
			return DashboardResult<Dashboard>.Failure(DashboardStatus.SignInRequired);
		}

		DashboardResult<StoredDashboard> current = await ReadAsync(user, id, DashboardAction.Edit, cancellationToken).ConfigureAwait(false);

		if (current.Value is null)
		{
			return DashboardResult<Dashboard>.Failure(current.Status, current.Errors);
		}

		if (current.Value.Content.SchemaVersion > DashboardDefinition.CURRENT_SCHEMA_VERSION)
		{
			return DashboardResult<Dashboard>.Failure(DashboardStatus.Invalid, ["A later version wrote this dashboard, so it cannot be saved here."]);
		}

		IReadOnlyList<string> problems = await CheckForSaveAsync(definition, cancellationToken).ConfigureAwait(false);

		if (problems.Count > 0)
		{
			return DashboardResult<Dashboard>.Failure(DashboardStatus.Invalid, problems);
		}

		DashboardResult<StoredDashboard> saved = await _store.UpdateAsync(user, id, expectedVersion, ContentOf(definition), cancellationToken).ConfigureAwait(false);

		return saved.Value is null
			? DashboardResult<Dashboard>.Failure(saved.Status, saved.Errors)
			: await OpenAsync(user, saved.Value, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async Task<DashboardResult<Dashboard>> CopyAsync(Guid id, string title, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(title);

		DashboardResult<Dashboard> source = await GetAsync(id, cancellationToken).ConfigureAwait(false);

		if (source.Value is null)
		{
			return source;
		}

		if (source.Value.Definition.SchemaVersion > DashboardDefinition.CURRENT_SCHEMA_VERSION)
		{
			return DashboardResult<Dashboard>.Failure(DashboardStatus.Invalid, ["A later version wrote this dashboard, so it cannot be copied here."]);
		}

		// Not checked against the data sources: a copy may hold widgets the copier cannot read, as the original does.
		DashboardDefinition copy = source.Value.Definition with { Title = title };
		IReadOnlyList<string> problems = _validator.Validate(copy);

		if (problems.Count > 0)
		{
			return DashboardResult<Dashboard>.Failure(DashboardStatus.Invalid, problems);
		}

		DashboardPrincipal? user = await _principals.GetPrincipalAsync(cancellationToken).ConfigureAwait(false);

		if (user is null)
		{
			return DashboardResult<Dashboard>.Failure(DashboardStatus.SignInRequired);
		}

		return await MayAsync(user, DashboardAction.Create, access: null, cancellationToken).ConfigureAwait(false)
			? await InsertAsync(user, copy, cancellationToken).ConfigureAwait(false)
			: DashboardResult<Dashboard>.Failure(DashboardStatus.NotFound);
	}

	/// <inheritdoc/>
	public async Task<DashboardResult> DeleteAsync(Guid id, CancellationToken cancellationToken = default)
	{
		(DashboardPrincipal? user, DashboardResult? refusal, _) = await AllowAsync(id, DashboardAction.Delete, cancellationToken).ConfigureAwait(false);

		if (refusal is not null)
		{
			return refusal;
		}

		DashboardResult deleted = await _store.DeleteAsync(user!, id, cancellationToken).ConfigureAwait(false);

		if (deleted.Status == DashboardStatus.Ok)
		{
			LogDeleted(_logger, id, user!.Subject, user.Issuer);
		}

		return deleted;
	}

	/// <inheritdoc/>
	public async Task<DashboardResult<IReadOnlyList<DashboardShare>>> GetSharesAsync(Guid id, CancellationToken cancellationToken = default)
	{
		(DashboardPrincipal? user, DashboardResult? refusal, _) = await AllowAsync(id, DashboardAction.Share, cancellationToken).ConfigureAwait(false);

		return refusal is null
			? await _store.GetSharesAsync(user!, id, cancellationToken).ConfigureAwait(false)
			: DashboardResult<IReadOnlyList<DashboardShare>>.Failure(refusal.Status, refusal.Errors);
	}

	/// <inheritdoc/>
	public async Task<DashboardResult> SetSharesAsync(Guid id, IReadOnlyList<DashboardShare> shares, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(shares);

		(DashboardPrincipal? user, DashboardResult? refusal, DashboardAccess? access) = await AllowAsync(id, DashboardAction.Share, cancellationToken).ConfigureAwait(false);

		if (refusal is not null)
		{
			return refusal;
		}

		if (CheckShares(shares) is { } problem)
		{
			return DashboardResult.Failure(DashboardStatus.Invalid, [problem]);
		}

		DashboardResult<IReadOnlyList<DashboardShare>> current = await _store.GetSharesAsync(user!, id, cancellationToken).ConfigureAwait(false);

		if (current.Value is null)
		{
			return DashboardResult.Failure(current.Status, current.Errors);
		}

		// Keeping or narrowing a share with everyone needs no role; adding or widening one does.
		bool widens = shares.Any(share => share.Kind == DashboardPrincipalKind.Everyone
			&& !current.Value.Any(existing => existing.Kind == DashboardPrincipalKind.Everyone && existing.Permission >= share.Permission));

		if (widens && !await MayAsync(user!, DashboardAction.ShareWithEveryone, access, cancellationToken).ConfigureAwait(false))
		{
			return DashboardResult.Failure(DashboardStatus.NotFound);
		}

		DashboardResult saved = await _store.SetSharesAsync(user!, id, shares, cancellationToken).ConfigureAwait(false);

		if (saved.Status == DashboardStatus.Ok)
		{
			LogSharesChanged(_logger, id, shares.Count, user!.Subject, user.Issuer);
		}

		return saved;
	}

	/// <inheritdoc/>
	public async Task<DashboardResult> SetPreferenceAsync(Guid id, DashboardPreference preference, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(preference);

		(DashboardPrincipal? user, DashboardResult? refusal, _) = await AllowAsync(id, DashboardAction.View, cancellationToken).ConfigureAwait(false);

		return refusal ?? await _store.SetPreferenceAsync(user!, id, preference, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async Task<DashboardResult<IReadOnlyList<DashboardRevision>>> ListRevisionsAsync(Guid id, CancellationToken cancellationToken = default)
	{
		// Edit, not view: an earlier state can hold what was removed before the dashboard was shared.
		(DashboardPrincipal? user, DashboardResult? refusal, _) = await AllowAsync(id, DashboardAction.Edit, cancellationToken).ConfigureAwait(false);

		return refusal is null
			? await _store.ListRevisionsAsync(user!, id, cancellationToken).ConfigureAwait(false)
			: DashboardResult<IReadOnlyList<DashboardRevision>>.Failure(refusal.Status, refusal.Errors);
	}

	/// <inheritdoc/>
	public async Task<DashboardResult<DashboardDefinition>> GetRevisionAsync(Guid id, long version, CancellationToken cancellationToken = default)
	{
		(DashboardPrincipal? user, DashboardResult? refusal, _) = await AllowAsync(id, DashboardAction.Edit, cancellationToken).ConfigureAwait(false);

		if (refusal is not null)
		{
			return DashboardResult<DashboardDefinition>.Failure(refusal.Status, refusal.Errors);
		}

		DashboardResult<DashboardContent> stored = await _store.GetRevisionAsync(user!, id, version, cancellationToken).ConfigureAwait(false);

		if (stored.Value is null)
		{
			return DashboardResult<DashboardDefinition>.Failure(stored.Status, stored.Errors);
		}

		IReadOnlyList<string> problems = _validator.Parse(stored.Value.Definition, out DashboardDefinition? definition);

		return problems.Count > 0 || definition is null
			? DashboardResult<DashboardDefinition>.Failure(DashboardStatus.Invalid, problems)
			: DashboardResult<DashboardDefinition>.Ok(_upgrader.Upgrade(definition).Definition);
	}

	// Who saved it can be a mail address, so viewers are not told.
	private static DashboardSummary WithoutEditor(DashboardSummary summary) => summary with { UpdatedBy = string.Empty };

	private static DashboardAccess AccessOf(DashboardSummary summary) => new(summary.IsOwner, summary.IsOwner ? null : summary.Permission);

	private static DashboardContent ContentOf(DashboardDefinition definition)
		=> new(definition.Title, definition.Description, DashboardDefinitionJson.Serialize(definition), definition.SchemaVersion);

	private static string? CheckShares(IReadOnlyList<DashboardShare> shares)
	{
		if (shares.Count > MAXIMUM_SHARES)
		{
			return "A dashboard has at most 50 shares.";
		}

		if (shares.Any(static share => share.Kind is not (DashboardPrincipalKind.Role or DashboardPrincipalKind.Everyone) || !Enum.IsDefined(share.Permission)))
		{
			return "A dashboard is shared with roles or everyone, for viewing or editing.";
		}

		if (shares.Any(static share => share.Kind == DashboardPrincipalKind.Role
			? string.IsNullOrWhiteSpace(share.Principal) || share.Principal.Length > MAXIMUM_PRINCIPAL
			: share.Principal is not null))
		{
			return "A share with a role names it, and a share with everyone names nobody.";
		}

		return shares.Select(static share => (share.Kind, share.Principal)).Distinct().Count() == shares.Count
			? null
			: "A role or everyone has one share.";
	}

	// An authorizer that fails grants nothing.
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "An authorizer is a plugin, and every failure of it is a refusal.")]
	private async Task<bool> MayAsync(DashboardPrincipal user, DashboardAction action, DashboardAccess? access, CancellationToken cancellationToken)
	{
		try
		{
			return await _authorizer.IsAllowedAsync(user, action, access, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
		{
			LogAuthorizerFailed(_logger, action, exception);

			return false;
		}
	}

	// What the user may not see and what they may not do answer alike.
	private async Task<DashboardResult<StoredDashboard>> ReadAsync(DashboardPrincipal user, Guid id, DashboardAction action, CancellationToken cancellationToken)
	{
		DashboardResult<StoredDashboard> stored = await _store.GetAsync(user, id, cancellationToken).ConfigureAwait(false);

		if (stored.Value is null)
		{
			return stored;
		}

		DashboardAccess access = AccessOf(stored.Value.Summary);

		return await MayAsync(user, DashboardAction.View, access, cancellationToken).ConfigureAwait(false)
			&& (action == DashboardAction.View || await MayAsync(user, action, access, cancellationToken).ConfigureAwait(false))
				? stored
				: DashboardResult<StoredDashboard>.Failure(DashboardStatus.NotFound);
	}

	private async Task<(DashboardPrincipal? User, DashboardResult? Refusal, DashboardAccess? Access)> AllowAsync(Guid id, DashboardAction action, CancellationToken cancellationToken)
	{
		if (await _principals.GetPrincipalAsync(cancellationToken).ConfigureAwait(false) is not { } user)
		{
			return (null, DashboardResult.Failure(DashboardStatus.SignInRequired), null);
		}

		DashboardResult<StoredDashboard> stored = await ReadAsync(user, id, action, cancellationToken).ConfigureAwait(false);

		return stored.Value is null
			? (user, DashboardResult.Failure(stored.Status, stored.Errors), null)
			: (user, null, AccessOf(stored.Value.Summary));
	}

	private async Task<DashboardResult<Dashboard>> OpenAsync(DashboardPrincipal user, StoredDashboard stored, CancellationToken cancellationToken)
	{
		IReadOnlyList<string> problems = _validator.Parse(stored.Content.Definition, out DashboardDefinition? definition);

		if (problems.Count > 0 || definition is null)
		{
			return DashboardResult<Dashboard>.Failure(DashboardStatus.Invalid, problems);
		}

		DefinitionUpgrade upgrade = _upgrader.Upgrade(definition);
		DashboardAccess access = AccessOf(stored.Summary);
		bool canEdit = await MayAsync(user, DashboardAction.Edit, access, cancellationToken).ConfigureAwait(false);
		DashboardSummary summary = canEdit ? stored.Summary : WithoutEditor(stored.Summary);
		bool everyone = await MayAsync(user, DashboardAction.ShareWithEveryone, access, cancellationToken).ConfigureAwait(false);

		return DashboardResult<Dashboard>.Ok(new Dashboard(summary, upgrade.Definition, upgrade.IsReadOnly || !canEdit, everyone));
	}

	private async Task<DashboardResult<Dashboard>> InsertAsync(DashboardPrincipal user, DashboardDefinition definition, CancellationToken cancellationToken)
	{
		DashboardResult<StoredDashboard> created = await _store.CreateAsync(user, ContentOf(definition), cancellationToken).ConfigureAwait(false);

		if (created.Value is null)
		{
			return DashboardResult<Dashboard>.Failure(created.Status, created.Errors);
		}

		LogCreated(_logger, created.Value.Summary.Id, user.Subject, user.Issuer);

		return await OpenAsync(user, created.Value, cancellationToken).ConfigureAwait(false);
	}

	// The limits always; what the sources declare where this host has the source of the user.
	private async Task<IReadOnlyList<string>> CheckForSaveAsync(DashboardDefinition definition, CancellationToken cancellationToken)
	{
		IReadOnlyList<string> problems = _validator.Validate(definition);

		if (problems.Count > 0)
		{
			return problems;
		}

		List<string> found = [];
		Dictionary<(string Source, string? Scope), DataCatalog> catalogs = [];

		foreach (DashboardWidget widget in definition.Widgets)
		{
			if (widget.Data is { } data && _dataSources.FirstOrDefault(source => string.Equals(source.Id, data.Source, StringComparison.Ordinal)) is { } dataSource)
			{
				if (!catalogs.TryGetValue((data.Source, data.Scope), out DataCatalog? catalog))
				{
					catalog = await dataSource.GetCatalogAsync(data.Scope, cancellationToken).ConfigureAwait(false);
					catalogs.Add((data.Source, data.Scope), catalog);
				}

				if (catalog.Status == DataStatus.Ok)
				{
					found.AddRange(_validator.ValidateWidget(definition, widget, catalog));
				}
			}
		}

		return [.. found.Distinct(StringComparer.Ordinal)];
	}

	[LocalizedLoggerMessage(LogLevel.Information, "Dashboard {DashboardId} was created by {Subject} of {Issuer}.")]
	private static partial void LogCreated(ILogger? logger, Guid dashboardId, string subject, string issuer);

	[LocalizedLoggerMessage(LogLevel.Information, "The shares of dashboard {DashboardId} were set to {ShareCount} by {Subject} of {Issuer}.")]
	private static partial void LogSharesChanged(ILogger? logger, Guid dashboardId, int shareCount, string subject, string issuer);

	[LocalizedLoggerMessage(LogLevel.Information, "Dashboard {DashboardId} was deleted by {Subject} of {Issuer}.")]
	private static partial void LogDeleted(ILogger? logger, Guid dashboardId, string subject, string issuer);

	[LocalizedLoggerMessage(LogLevel.Warning, "The dashboard authorizer failed on the action {Action}, which is refused.")]
	private static partial void LogAuthorizerFailed(ILogger? logger, DashboardAction action, Exception exception);
}
