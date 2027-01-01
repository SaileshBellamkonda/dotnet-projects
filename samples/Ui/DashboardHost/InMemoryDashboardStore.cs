// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui.DashboardHost;

/// <summary>
/// Keeps dashboards in memory, so that the sample needs no database. Everything is lost when the process ends.
/// </summary>
/// <remarks>Like every <see cref="IDashboardStore"/> it decides by owner and shares who may read and write.</remarks>
[SuppressMessage("Performance", "CA1812", Justification = "Created by the service provider.")]
internal sealed class InMemoryDashboardStore(TimeProvider time) : IDashboardStore
{
	private const int KEPT_REVISIONS = 20;

	private readonly Lock _gate = new();
	private readonly Dictionary<Guid, Entry> _entries = [];
	private readonly Dictionary<(string Issuer, string Subject, Guid Id), DashboardPreference> _preferences = [];

	public Task<DashboardResult<IReadOnlyList<DashboardSummary>>> ListAsync(DashboardPrincipal principal, CancellationToken cancellationToken = default)
	{
		lock (_gate)
		{
			return Task.FromResult(DashboardResult<IReadOnlyList<DashboardSummary>>.Ok(
			[
				.. _entries.Values.Where(entry => Permission(principal, entry) is not null)
					.OrderBy(static entry => entry.Content.Name, StringComparer.CurrentCultureIgnoreCase)
					.Select(entry => Summary(principal, entry)),
			]));
		}
	}

	public Task<DashboardResult<StoredDashboard>> GetAsync(DashboardPrincipal principal, Guid id, CancellationToken cancellationToken = default)
		=> ReadAsync(principal, id, DashboardPermission.View, entry => new StoredDashboard(Summary(principal, entry), entry.Content));

	public Task<DashboardResult<StoredDashboard>> CreateAsync(DashboardPrincipal principal, DashboardContent content, CancellationToken cancellationToken = default)
	{
		lock (_gate)
		{
			Entry entry = new(principal) { Content = content, UpdatedAt = time.GetUtcNow(), UpdatedBy = principal.Subject };
			entry.Revisions.Add(new(new(entry.Version, entry.UpdatedAt, principal.Subject), content));
			_entries.Add(entry.Id, entry);

			return Task.FromResult(DashboardResult<StoredDashboard>.Ok(new(Summary(principal, entry), content)));
		}
	}

	public Task<DashboardResult<StoredDashboard>> UpdateAsync(DashboardPrincipal principal, Guid id, long expectedVersion, DashboardContent content, CancellationToken cancellationToken = default)
	{
		lock (_gate)
		{
			if (!_entries.TryGetValue(id, out Entry? entry) || Permission(principal, entry) is not DashboardPermission.Edit)
			{
				return Task.FromResult(DashboardResult<StoredDashboard>.Failure(DashboardStatus.NotFound));
			}

			if (entry.Version != expectedVersion)
			{
				return Task.FromResult(DashboardResult<StoredDashboard>.Failure(DashboardStatus.Conflict));
			}

			entry.Version++;
			entry.Content = content;
			entry.UpdatedAt = time.GetUtcNow();
			entry.UpdatedBy = principal.Subject;
			entry.Revisions.Insert(0, new(new(entry.Version, entry.UpdatedAt, principal.Subject), content));

			if (entry.Revisions.Count > KEPT_REVISIONS)
			{
				entry.Revisions.RemoveAt(KEPT_REVISIONS);
			}

			return Task.FromResult(DashboardResult<StoredDashboard>.Ok(new(Summary(principal, entry), content)));
		}
	}

	public Task<DashboardResult> DeleteAsync(DashboardPrincipal principal, Guid id, CancellationToken cancellationToken = default)
		=> WriteAsync(principal, id, entry => Manages(principal, entry), _ => _entries.Remove(id));

	public Task<DashboardResult<IReadOnlyList<DashboardShare>>> GetSharesAsync(DashboardPrincipal principal, Guid id, CancellationToken cancellationToken = default)
	{
		lock (_gate)
		{
			return Task.FromResult(_entries.TryGetValue(id, out Entry? entry) && Manages(principal, entry)
				? DashboardResult<IReadOnlyList<DashboardShare>>.Ok([.. entry.Shares])
				: DashboardResult<IReadOnlyList<DashboardShare>>.Failure(DashboardStatus.NotFound));
		}
	}

	public Task<DashboardResult> SetSharesAsync(DashboardPrincipal principal, Guid id, IReadOnlyList<DashboardShare> shares, CancellationToken cancellationToken = default)
		=> WriteAsync(principal, id, entry => Manages(principal, entry), entry =>
		{
			entry.Shares.Clear();
			entry.Shares.AddRange(shares);
		});

	public Task<DashboardResult> SetPreferenceAsync(DashboardPrincipal principal, Guid id, DashboardPreference preference, CancellationToken cancellationToken = default)
		=> WriteAsync(principal, id, entry => Permission(principal, entry) is not null, _ =>
		{
			if (preference.IsDefault)
			{
				foreach ((string Issuer, string Subject, Guid Id) key in _preferences.Keys.Where(key => key.Issuer == principal.Issuer && key.Subject == principal.Subject).ToList())
				{
					_preferences[key] = _preferences[key] with { IsDefault = false };
				}
			}

			_preferences[(principal.Issuer, principal.Subject, id)] = preference;
		});

	public Task<DashboardResult<IReadOnlyList<DashboardRevision>>> ListRevisionsAsync(DashboardPrincipal principal, Guid id, CancellationToken cancellationToken = default)
		=> ReadAsync<IReadOnlyList<DashboardRevision>>(principal, id, DashboardPermission.View, static entry => [.. entry.Revisions.Select(static saved => saved.Revision)]);

	public Task<DashboardResult<DashboardContent>> GetRevisionAsync(DashboardPrincipal principal, Guid id, long version, CancellationToken cancellationToken = default)
	{
		lock (_gate)
		{
			return Task.FromResult(
				_entries.TryGetValue(id, out Entry? entry) && Permission(principal, entry) is not null
					&& entry.Revisions.Find(saved => saved.Revision.Version == version) is { } found
					? DashboardResult<DashboardContent>.Ok(found.Content)
					: DashboardResult<DashboardContent>.Failure(DashboardStatus.NotFound));
		}
	}

	private static bool Owns(DashboardPrincipal principal, Entry entry)
		=> entry.Owner.Issuer == principal.Issuer && entry.Owner.Subject == principal.Subject;

	private static bool Manages(DashboardPrincipal principal, Entry entry) => principal.IsAdministrator || Owns(principal, entry);

	private static DashboardPermission? Permission(DashboardPrincipal principal, Entry entry)
		=> Manages(principal, entry)
			? DashboardPermission.Edit
			: entry.Shares
				.Where(share => share.Kind == DashboardPrincipalKind.Everyone || principal.Roles.Contains(share.Principal))
				.Select(static share => (DashboardPermission?)share.Permission)
				.Max();

	private DashboardSummary Summary(DashboardPrincipal principal, Entry entry)
	{
		DashboardPreference preference = _preferences.GetValueOrDefault((principal.Issuer, principal.Subject, entry.Id)) ?? new(false, false);

		return new(entry.Id, entry.Content.Name, entry.Content.Description, entry.Version, Owns(principal, entry),
			Permission(principal, entry) ?? DashboardPermission.View, preference.IsFavorite, preference.IsDefault, entry.UpdatedAt, entry.UpdatedBy);
	}

	private Task<DashboardResult<T>> ReadAsync<T>(DashboardPrincipal principal, Guid id, DashboardPermission needed, Func<Entry, T> read)
		where T : class
	{
		lock (_gate)
		{
			return Task.FromResult(_entries.TryGetValue(id, out Entry? entry) && Permission(principal, entry) >= needed
				? DashboardResult<T>.Ok(read(entry))
				: DashboardResult<T>.Failure(DashboardStatus.NotFound));
		}
	}

	private Task<DashboardResult> WriteAsync(DashboardPrincipal principal, Guid id, Func<Entry, bool> allowed, Action<Entry> write)
	{
		lock (_gate)
		{
			if (!_entries.TryGetValue(id, out Entry? entry) || !allowed(entry))
			{
				return Task.FromResult(DashboardResult.Failure(DashboardStatus.NotFound));
			}

			write(entry);

			return Task.FromResult(DashboardResult.Ok());
		}
	}

	private sealed record Saved(DashboardRevision Revision, DashboardContent Content);

	private sealed class Entry(DashboardPrincipal owner)
	{
		public Guid Id { get; } = Guid.CreateVersion7();

		public DashboardPrincipal Owner { get; } = owner;

		public required DashboardContent Content { get; set; }

		public required DateTimeOffset UpdatedAt { get; set; }

		public required string UpdatedBy { get; set; }

		public long Version { get; set; } = 1;

		public List<DashboardShare> Shares { get; } = [];

		public List<Saved> Revisions { get; } = [];
	}
}
