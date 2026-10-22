// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.Workflow.Harness;

/// <summary>
/// A scriptable fake of <see cref="ITicketDedupSteps"/> for one ITSM instance (one service key): it records every request and answers from a script.
/// </summary>
/// <param name="key">The service key it is registered under, or <c>default</c>.</param>
/// <remarks>
/// The steps are called from thread-pool threads (the harness dispatches each step on its own task), so every list is guarded by a lock. A script delegate may throw to make the step fail.
/// </remarks>
internal sealed class FakeTicketDedupClient(string key) : ITicketDedupSteps
{
	private readonly Lock _gate = new();
	private readonly List<TicketDuplicateFindRequestV1> _findRequests = [];
	private readonly List<TicketDuplicateResolveRequestV1> _resolveRequests = [];

	/// <summary>
	/// Gets the service key the fake is registered under.
	/// </summary>
	/// <value>The key, or <c>default</c>.</value>
	public string Key { get; } = key;

	/// <summary>
	/// Gets or sets the script of the find step, which receives the request and the number of the call (from 1).
	/// </summary>
	/// <value>The script; a find that returns no duplicates when <see langword="null"/>.</value>
	public Func<TicketDuplicateFindRequestV1, int, TicketDuplicateFindResultV1>? OnFind { get; set; }

	/// <summary>
	/// Gets or sets the script of the resolve step, which receives the request and the number of the call (from 1).
	/// </summary>
	/// <value>The script; every ticket is resolved when <see langword="null"/>.</value>
	public Func<TicketDuplicateResolveRequestV1, int, TicketDuplicateResolveResultV1>? OnResolve { get; set; }

	/// <summary>
	/// Gets a snapshot of the requests the find step received, in call order.
	/// </summary>
	/// <value>The requests.</value>
	public IReadOnlyList<TicketDuplicateFindRequestV1> FindRequests
	{
		get
		{
			lock (_gate)
			{
				return [.. _findRequests];
			}
		}
	}

	/// <summary>
	/// Gets a snapshot of the requests the resolve step received, in call order.
	/// </summary>
	/// <value>The requests.</value>
	public IReadOnlyList<TicketDuplicateResolveRequestV1> ResolveRequests
	{
		get
		{
			lock (_gate)
			{
				return [.. _resolveRequests];
			}
		}
	}

	/// <inheritdoc/>
	public Task<TicketDuplicateFindResultV1> FindDuplicatesV1Async(TicketDuplicateFindRequestV1 request, CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();

		int call;
		lock (_gate)
		{
			_findRequests.Add(request);
			call = _findRequests.Count;
		}

		return Task.FromResult(OnFind?.Invoke(request, call) ?? new TicketDuplicateFindResultV1());
	}

	/// <inheritdoc/>
	public Task<TicketDuplicateResolveResultV1> ResolveDuplicatesV1Async(TicketDuplicateResolveRequestV1 request, CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();

		int call;
		lock (_gate)
		{
			_resolveRequests.Add(request);
			call = _resolveRequests.Count;
		}

		return Task.FromResult(OnResolve?.Invoke(request, call) ?? AllResolved(request));
	}

	/// <summary>
	/// Answers a resolve request by reporting every ticket as resolved.
	/// </summary>
	/// <param name="request">The request.</param>
	/// <returns>The result.</returns>
	public static TicketDuplicateResolveResultV1 AllResolved(TicketDuplicateResolveRequestV1 request)
	{
		ArgumentNullException.ThrowIfNull(request);
		return new TicketDuplicateResolveResultV1([.. request.Items.Select(static item => new TicketResolveOutcomeV1(item.Duplicate.Id, item.Duplicate.Group, item.Primary.Id, TicketResolveStatus.Resolved))]);
	}

	/// <summary>
	/// Builds a find result from a list of primaries and their duplicates, with one group summary for each group named.
	/// </summary>
	/// <param name="groups">The assignment groups of the run, in order.</param>
	/// <param name="found">The matches: primary group, primary record, duplicate group, then the duplicate records.</param>
	/// <returns>The result, with the groups, primaries and duplicates filled in.</returns>
	public static TicketDuplicateFindResultV1 Found(IReadOnlyList<string> groups, params (string PrimaryGroup, TicketRecordV1 Primary, string DuplicateGroup, TicketRecordV1[] Duplicates)[] found)
	{
		ArgumentNullException.ThrowIfNull(groups);
		ArgumentNullException.ThrowIfNull(found);

		Dictionary<string, Dictionary<string, Dictionary<string, IReadOnlyList<TicketRecordV1>>>> duplicates = [];
		Dictionary<string, TicketRecordV1> primaries = [];
		foreach ((string primaryGroup, TicketRecordV1 primary, string duplicateGroup, TicketRecordV1[] list) in found)
		{
			if (!duplicates.TryGetValue(primaryGroup, out Dictionary<string, Dictionary<string, IReadOnlyList<TicketRecordV1>>>? byPrimary))
			{
				byPrimary = [];
				duplicates[primaryGroup] = byPrimary;
			}

			if (!byPrimary.TryGetValue(primary.Id, out Dictionary<string, IReadOnlyList<TicketRecordV1>>? byGroup))
			{
				byGroup = [];
				byPrimary[primary.Id] = byGroup;
			}

			byGroup[duplicateGroup] = list;
			primaries[primary.Id] = primary;
		}

		return new TicketDuplicateFindResultV1
		{
			Duplicates = duplicates,
			Primaries = primaries,
			Groups = [.. groups.Select((group, index) => new TicketDedupGroupSummaryV1(group, index, 0, false, primaries.Values.Count(p => p.Group == group), 0))],
		};
	}
}
