// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Dashboards.Ui.Server.Tests;

/// <summary>A store in memory that checks owner and shares itself, as a real one does.</summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage("Performance", "CA1812", Justification = "Created by the service provider.")]
internal sealed class InMemoryDashboardStore : IDashboardStore
{
	private static readonly DateTimeOffset _now = new(2026, 7, 1, 12, 0, 10, TimeSpan.Zero);

	public const int KEPT_REVISIONS = 3;

	private readonly Dictionary<Guid, Entry> _entries = [];
	private readonly Dictionary<(string User, Guid Id), DashboardPreference> _preferences = [];

	public int Calls { get; private set; }

	public int Writes { get; private set; }

	public Guid Seed(DashboardPrincipal owner, string json, int schemaVersion = 1)
	{
		Entry entry = new(owner) { Content = new("Seeded", string.Empty, json, schemaVersion) };
		_entries[entry.Id] = entry;

		return entry.Id;
	}

	public DashboardContent Content(Guid id) => _entries[id].Content;

	public Task<DashboardResult<IReadOnlyList<DashboardSummary>>> ListAsync(DashboardPrincipal principal, CancellationToken cancellationToken = default)
	{
		Calls++;

		return Task.FromResult(DashboardResult<IReadOnlyList<DashboardSummary>>.Ok(
			[.. _entries.Values.Where(entry => Access(principal, entry) is not null).Select(entry => Summary(principal, entry))]));
	}

	public Task<DashboardResult<StoredDashboard>> GetAsync(DashboardPrincipal principal, Guid id, CancellationToken cancellationToken = default)
		=> ReadAsync(principal, id, static _ => true, entry => new StoredDashboard(Summary(principal, entry), entry.Content));

	public Task<DashboardResult<StoredDashboard>> CreateAsync(DashboardPrincipal principal, DashboardContent content, CancellationToken cancellationToken = default)
	{
		Calls++;
		Writes++;
		Entry entry = new(principal) { Content = content };
		entry.Revisions.Add((1, content, principal.Subject));
		_entries[entry.Id] = entry;

		return Task.FromResult(DashboardResult<StoredDashboard>.Ok(new StoredDashboard(Summary(principal, entry), content)));
	}

	public Task<DashboardResult<StoredDashboard>> UpdateAsync(DashboardPrincipal principal, Guid id, long expectedVersion, DashboardContent content, CancellationToken cancellationToken = default)
	{
		Calls++;

		if (!_entries.TryGetValue(id, out Entry? entry) || Access(principal, entry) is not DashboardPermission.Edit)
		{
			return Task.FromResult(DashboardResult<StoredDashboard>.Failure(DashboardStatus.NotFound));
		}

		if (entry.Version != expectedVersion)
		{
			return Task.FromResult(DashboardResult<StoredDashboard>.Failure(DashboardStatus.Conflict));
		}

		Writes++;
		entry.Version++;
		entry.Content = content;
		entry.Revisions.Insert(0, (entry.Version, content, principal.Subject));
		entry.Revisions.RemoveRange(Math.Min(KEPT_REVISIONS, entry.Revisions.Count), Math.Max(0, entry.Revisions.Count - KEPT_REVISIONS));

		return Task.FromResult(DashboardResult<StoredDashboard>.Ok(new StoredDashboard(Summary(principal, entry), content)));
	}

	public Task<DashboardResult> DeleteAsync(DashboardPrincipal principal, Guid id, CancellationToken cancellationToken = default)
		=> WriteAsync(principal, id, IsOwner, () => _entries.Remove(id));

	public Task<DashboardResult<IReadOnlyList<DashboardShare>>> GetSharesAsync(DashboardPrincipal principal, Guid id, CancellationToken cancellationToken = default)
		=> ReadAsync<IReadOnlyList<DashboardShare>>(principal, id, entry => IsOwner(principal, entry), static entry => [.. entry.Shares]);

	public Task<DashboardResult> SetSharesAsync(DashboardPrincipal principal, Guid id, IReadOnlyList<DashboardShare> shares, CancellationToken cancellationToken = default)
		=> WriteAsync(principal, id, IsOwner, () =>
		{
			_entries[id].Shares.Clear();
			_entries[id].Shares.AddRange(shares);
		});

	public Task<DashboardResult> SetPreferenceAsync(DashboardPrincipal principal, Guid id, DashboardPreference preference, CancellationToken cancellationToken = default)
		=> WriteAsync(principal, id, (user, entry) => Access(user, entry) is not null, () =>
		{
			if (preference.IsDefault)
			{
				foreach ((string User, Guid Id) key in _preferences.Keys.Where(key => key.User == principal.Subject).ToList())
				{
					_preferences[key] = _preferences[key] with { IsDefault = false };
				}
			}

			_preferences[(principal.Subject, id)] = preference;
		});

	public Task<DashboardResult<IReadOnlyList<DashboardRevision>>> ListRevisionsAsync(DashboardPrincipal principal, Guid id, CancellationToken cancellationToken = default)
		=> ReadAsync<IReadOnlyList<DashboardRevision>>(principal, id, static _ => true, static entry => [.. entry.Revisions.Select(static revision => new DashboardRevision(revision.Version, _now, revision.By))]);

	public Task<DashboardResult<DashboardContent>> GetRevisionAsync(DashboardPrincipal principal, Guid id, long version, CancellationToken cancellationToken = default)
		=> ReadAsync(principal, id, entry => entry.Revisions.Any(revision => revision.Version == version), entry => entry.Revisions.Single(revision => revision.Version == version).Content);

	private static bool IsOwner(DashboardPrincipal principal, Entry entry)
		=> principal.IsAdministrator || (entry.Owner.Issuer == principal.Issuer && entry.Owner.Subject == principal.Subject);

	private static DashboardPermission? Access(DashboardPrincipal principal, Entry entry)
	{
		if (IsOwner(principal, entry))
		{
			return DashboardPermission.Edit;
		}

		return entry.Shares
			.Where(share => share.Kind == DashboardPrincipalKind.Everyone || (share.Kind == DashboardPrincipalKind.Role && principal.Roles.Contains(share.Principal)))
			.Select(static share => (DashboardPermission?)share.Permission)
			.Max();
	}

	private DashboardSummary Summary(DashboardPrincipal principal, Entry entry)
	{
		DashboardPreference preference = _preferences.GetValueOrDefault((principal.Subject, entry.Id)) ?? new(false, false);
		bool owner = entry.Owner.Issuer == principal.Issuer && entry.Owner.Subject == principal.Subject;

		return new(entry.Id, entry.Content.Name, entry.Content.Description, entry.Version, owner, Access(principal, entry) ?? DashboardPermission.View, preference.IsFavorite, preference.IsDefault, _now, entry.Owner.Subject);
	}

	private Task<DashboardResult<T>> ReadAsync<T>(DashboardPrincipal principal, Guid id, Func<Entry, bool> allowed, Func<Entry, T> read)
		where T : class
	{
		Calls++;

		return Task.FromResult(_entries.TryGetValue(id, out Entry? entry) && Access(principal, entry) is not null && allowed(entry)
			? DashboardResult<T>.Ok(read(entry))
			: DashboardResult<T>.Failure(DashboardStatus.NotFound));
	}

	private Task<DashboardResult> WriteAsync(DashboardPrincipal principal, Guid id, Func<DashboardPrincipal, Entry, bool> allowed, Action write)
	{
		Calls++;

		if (!_entries.TryGetValue(id, out Entry? entry) || !allowed(principal, entry))
		{
			return Task.FromResult(DashboardResult.Failure(DashboardStatus.NotFound));
		}

		Writes++;
		write();

		return Task.FromResult(DashboardResult.Ok());
	}

	private sealed class Entry(DashboardPrincipal owner)
	{
		public Guid Id { get; } = Guid.NewGuid();

		public DashboardPrincipal Owner { get; } = owner;

		public required DashboardContent Content { get; set; }

		public long Version { get; set; } = 1;

		public List<DashboardShare> Shares { get; } = [];

		public List<(long Version, DashboardContent Content, string By)> Revisions { get; } = [];
	}
}
