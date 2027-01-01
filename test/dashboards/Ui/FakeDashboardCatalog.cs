// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Dashboards.Ui.Tests;

internal sealed class FakeDashboardCatalog : IDashboardCatalog
{
	public static readonly Guid Id = Guid.Parse("11111111-1111-1111-1111-111111111111");

	public List<DashboardSummary> Summaries { get; } = [];

	public DashboardStatus Status { get; set; } = DashboardStatus.Ok;

	public DashboardDefinition Definition { get; set; } = Fixtures.Definition();

	public bool IsReadOnly { get; set; }

	// Holds back the answer of GetAsync until it is completed.
	public TaskCompletionSource? Gate { get; set; }

	public List<DashboardDefinition> Created { get; } = [];

	public int Reads { get; private set; }

	public DashboardStatus SaveStatus { get; set; } = DashboardStatus.Ok;

	public IReadOnlyList<string> SaveErrors { get; set; } = [];

	public DashboardPermission Permission { get; set; } = DashboardPermission.Edit;

	public List<(Guid Id, long Version, DashboardDefinition Definition)> Updated { get; } = [];

	public List<(Guid Id, string Title)> Copied { get; } = [];

	public List<Guid> Deleted { get; } = [];

	public List<(Guid Id, DashboardPreference Preference)> Preferences { get; } = [];

	public bool CanShareWithEveryone { get; set; }

	public List<DashboardShare> Shares { get; } = [];

	public List<IReadOnlyList<DashboardShare>> SavedShares { get; } = [];

	public Task<DashboardResult<IReadOnlyList<DashboardSummary>>> ListAsync(CancellationToken cancellationToken = default)
	{
		Reads++;

		return Task.FromResult(Status == DashboardStatus.Ok
			? DashboardResult<IReadOnlyList<DashboardSummary>>.Ok(Summaries)
			: DashboardResult<IReadOnlyList<DashboardSummary>>.Failure(Status));
	}

	public async Task<DashboardResult<Dashboard>> GetAsync(Guid id, CancellationToken cancellationToken = default)
	{
		Reads++;

		if (Gate is { } gate)
		{
			await gate.Task.ConfigureAwait(false);
		}

		return (Status == DashboardStatus.Ok
			? DashboardResult<Dashboard>.Ok(new Dashboard(Fixtures.Summary(id, Definition.Title, Permission == DashboardPermission.Edit), Definition, IsReadOnly, CanShareWithEveryone))
			: DashboardResult<Dashboard>.Failure(Status));
	}

	public Task<DashboardResult<Dashboard>> CreateAsync(DashboardDefinition definition, CancellationToken cancellationToken = default)
	{
		Created.Add(definition);

		return Task.FromResult(DashboardResult<Dashboard>.Ok(new Dashboard(Fixtures.Summary(Id, definition.Title), definition, false, false)));
	}

	public Task<DashboardResult<Dashboard>> UpdateAsync(Guid id, long expectedVersion, DashboardDefinition definition, CancellationToken cancellationToken = default)
	{
		Updated.Add((id, expectedVersion, definition));

		return Task.FromResult(SaveStatus == DashboardStatus.Ok
			? DashboardResult<Dashboard>.Ok(new Dashboard(Fixtures.Summary(id, definition.Title), definition, false, false))
			: DashboardResult<Dashboard>.Failure(SaveStatus, SaveErrors));
	}

	public Task<DashboardResult<Dashboard>> CopyAsync(Guid id, string title, CancellationToken cancellationToken = default)
	{
		Copied.Add((id, title));

		return Task.FromResult(DashboardResult<Dashboard>.Ok(new Dashboard(Fixtures.Summary(Id, title), Definition, false, false)));
	}

	public Task<DashboardResult> DeleteAsync(Guid id, CancellationToken cancellationToken = default)
	{
		Deleted.Add(id);

		return Task.FromResult(DashboardResult.Ok());
	}

	public Task<DashboardResult<IReadOnlyList<DashboardShare>>> GetSharesAsync(Guid id, CancellationToken cancellationToken = default)
		=> Task.FromResult(DashboardResult<IReadOnlyList<DashboardShare>>.Ok(Shares));

	public Task<DashboardResult> SetSharesAsync(Guid id, IReadOnlyList<DashboardShare> shares, CancellationToken cancellationToken = default)
	{
		SavedShares.Add(shares);

		return Task.FromResult(DashboardResult.Ok());
	}

	public Task<DashboardResult> SetPreferenceAsync(Guid id, DashboardPreference preference, CancellationToken cancellationToken = default)
	{
		Preferences.Add((id, preference));

		return Task.FromResult(DashboardResult.Ok());
	}

	public Task<DashboardResult<IReadOnlyList<DashboardRevision>>> ListRevisionsAsync(Guid id, CancellationToken cancellationToken = default) => throw new NotSupportedException();

	public Task<DashboardResult<DashboardDefinition>> GetRevisionAsync(Guid id, long version, CancellationToken cancellationToken = default) => throw new NotSupportedException();
}
