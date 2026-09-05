// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.Workflow.Planning;

/// <summary>
/// Finds the duplicates among the tickets of an ordered list of assignment groups. A pure algorithm: it reads nothing but its arguments.
/// </summary>
/// <remarks>
/// <para>
/// The groups are walked in order, and the tickets of a group in the order given (oldest first by default). Each ticket is compared with the <em>primaries</em> the scope allows, lower-order
/// groups first and then its own group: <see cref="TicketDedupScope.CrossGroup"/> compares with lower-order groups only, <see cref="TicketDedupScope.WithinGroup"/> with its own group
/// only, and <see cref="TicketDedupScope.All"/> with both. The first primary the rule matches claims the ticket as its duplicate. A ticket that nothing claims becomes a primary.
/// </para>
/// <para>
/// Which primaries are reported and counted depends on the scope. <see cref="TicketDedupScope.WithinGroup"/> reports only the primaries that have at least one duplicate.
/// <see cref="TicketDedupScope.CrossGroup"/> and <see cref="TicketDedupScope.All"/> report every primary of every group, with or without duplicates. When the comparison budget stops the
/// run, that is every primary found before the stop; the ticket being compared and the tickets after it are not reported. Reported primaries that share an identifier get one entry and are each
/// counted: the entry is the one that has duplicates, else the first; when several have duplicates, it is the one whose duplicate was claimed last.
/// </para>
/// <para>
/// A claimed ticket never becomes a primary, so there are no chains (a ticket that equals two others is a duplicate of the first one, and the second is not a duplicate of the first's
/// duplicate), and a ticket is claimed once. A ticket is never compared with itself, nor with a ticket that has the same record identifier. Tickets with a different bucket are never
/// compared, which is how <see cref="TicketDedupInputV1.ExactMatchFields"/> cuts the quadratic cost.
/// </para>
/// <para>
/// The matcher stops at <c>maxComparisons</c> evaluations of the rule and reports <see cref="TicketMatchResult.Truncated"/>: a runaway rule or a very large group cannot hold the
/// worker, and a partial result is never mistaken for a complete one. The cancellation token is checked before every evaluation, so a step that is cancelled stops within one
/// evaluation. The comparison is made on a shared pair object whose members are set and removed around each evaluation, so no
/// ticket is copied and none keeps a parent between evaluations.
/// </para>
/// </remarks>
internal static class TicketDuplicateMatcher
{
	/// <summary>
	/// Finds the duplicates.
	/// </summary>
	/// <param name="groups">The groups in order; the first is the most primary.</param>
	/// <param name="scope">The effective scope.</param>
	/// <param name="maxComparisons">The most evaluations of the rule to make.</param>
	/// <param name="isDuplicate">Decides one pair. It gets <c>{ "primary", "candidate", "primaryGroup", "candidateGroup" }</c> and must not keep it.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that is checked before each evaluation of the rule.</param>
	/// <returns>The duplicates found, in the order they were found, and the primaries the scope reports.</returns>
	/// <exception cref="InvalidOperationException"><paramref name="isDuplicate"/> failed with a <see cref="JsonLogicException"/>: the rule cannot be evaluated for one of the pairs.</exception>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
	public static TicketMatchResult Match(IReadOnlyList<TicketMatchGroup> groups, TicketDedupScope scope, long maxComparisons, Func<JsonObject, bool> isDuplicate, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(groups);
		ArgumentNullException.ThrowIfNull(isDuplicate);
		ArgumentOutOfRangeException.ThrowIfNegative(maxComparisons);

		int groupCount = groups.Count;
		Dictionary<string, List<TicketMatchEntry>>[] primaries = new Dictionary<string, List<TicketMatchEntry>>[groupCount];
		for (int index = 0; index < groupCount; index++)
		{
			primaries[index] = new Dictionary<string, List<TicketMatchEntry>>(StringComparer.Ordinal);
		}

		List<(TicketMatchEntry Primary, int PrimaryGroup, TicketMatchEntry Duplicate, int DuplicateGroup)> claims = [];

		// The primaries to report whether or not they have duplicates, in walk order, which the per-bucket dictionaries lose. Stays empty with WithinGroup.
		List<(TicketMatchEntry Ticket, int Group)> unclaimed = [];
		JsonObject pair = [];
		long comparisons = 0;
		bool truncated = false;

		for (int groupIndex = 0; groupIndex < groupCount && !truncated; groupIndex++)
		{
			TicketMatchGroup group = groups[groupIndex];
			int first = scope is TicketDedupScope.WithinGroup ? groupIndex : 0;
			int last = scope is TicketDedupScope.CrossGroup ? groupIndex - 1 : groupIndex;

			foreach (TicketMatchEntry ticket in group.Tickets)
			{
				TicketMatchEntry? claimedBy = null;
				int claimedByGroup = -1;

				pair[ServiceNowWorkflowConstants.RULE_DATA_CANDIDATE] = ticket.Node;
				try
				{
					for (int candidateGroup = first; candidateGroup <= last && claimedBy is null && !truncated; candidateGroup++)
					{
						if (!primaries[candidateGroup].TryGetValue(ticket.Bucket, out List<TicketMatchEntry>? candidates))
						{
							continue;
						}

						foreach (TicketMatchEntry primary in candidates)
						{
							if (ReferenceEquals(primary, ticket) || string.Equals(primary.Record.RecordId, ticket.Record.RecordId, StringComparison.Ordinal))
							{
								continue;
							}

							if (comparisons >= maxComparisons)
							{
								truncated = true;
								break;
							}

							cancellationToken.ThrowIfCancellationRequested();
							comparisons++;
							if (Evaluate(pair, primary, groups[candidateGroup].Group, ticket, group.Group, isDuplicate))
							{
								claimedBy = primary;
								claimedByGroup = candidateGroup;
								break;
							}
						}
					}
				}
				finally
				{
					pair.Remove(ServiceNowWorkflowConstants.RULE_DATA_CANDIDATE);
				}

				if (truncated)
				{
					// The ticket was not fully compared, so it is neither a primary nor a duplicate.
					break;
				}

				if (claimedBy is null)
				{
					if (!primaries[groupIndex].TryGetValue(ticket.Bucket, out List<TicketMatchEntry>? bucket))
					{
						bucket = [];
						primaries[groupIndex][ticket.Bucket] = bucket;
					}

					bucket.Add(ticket);
					if (scope is not TicketDedupScope.WithinGroup)
					{
						unclaimed.Add((ticket, groupIndex));
					}
				}
				else
				{
					claims.Add((claimedBy, claimedByGroup, ticket, groupIndex));
				}
			}
		}

		return Build(groups, claims, unclaimed, comparisons, truncated);
	}

	private static bool Evaluate(JsonObject pair, TicketMatchEntry primary, string primaryGroup, TicketMatchEntry candidate, string candidateGroup, Func<JsonObject, bool> isDuplicate)
	{
		pair[ServiceNowWorkflowConstants.RULE_DATA_PRIMARY] = primary.Node;
		pair[ServiceNowWorkflowConstants.RULE_DATA_PRIMARY_GROUP] = JsonValue.Create(primaryGroup);
		pair[ServiceNowWorkflowConstants.RULE_DATA_CANDIDATE_GROUP] = JsonValue.Create(candidateGroup);
		try
		{
			return isDuplicate(pair);
		}
		catch (JsonLogicException exception)
		{
			throw new InvalidOperationException(
				string.Create(CultureInfo.InvariantCulture, $"The comparison rule cannot be evaluated for the tickets '{primary.Record.Id}' and '{candidate.Record.Id}': {exception.Message} Guard a field that can be empty, or use a derived field with SkipIfEmpty."),
				exception);
		}
		finally
		{
			pair.Remove(ServiceNowWorkflowConstants.RULE_DATA_PRIMARY);
			pair.Remove(ServiceNowWorkflowConstants.RULE_DATA_PRIMARY_GROUP);
			pair.Remove(ServiceNowWorkflowConstants.RULE_DATA_CANDIDATE_GROUP);
		}
	}

	private static TicketMatchResult Build(
		IReadOnlyList<TicketMatchGroup> groups,
		List<(TicketMatchEntry Primary, int PrimaryGroup, TicketMatchEntry Duplicate, int DuplicateGroup)> claims,
		List<(TicketMatchEntry Ticket, int Group)> unclaimed,
		long comparisons,
		bool truncated)
	{
		Dictionary<string, Dictionary<string, Dictionary<string, IReadOnlyList<TicketRecordV1>>>> duplicates = new(StringComparer.Ordinal);
		Dictionary<string, TicketRecordV1> reported = new(StringComparer.Ordinal);
		int[] primaryCounts = new int[groups.Count];
		int[] duplicateCounts = new int[groups.Count];
		HashSet<TicketMatchEntry> counted = [];

		// Before the claims, so that the entries stay in walk order. A claim then overwrites the entry of its identifier, so a primary with duplicates wins over one without:
		// resolution reads the record identifier from here.
		foreach ((TicketMatchEntry ticket, int group) in unclaimed)
		{
			_ = reported.TryAdd(ticket.Record.Id, ticket.Record);
			if (counted.Add(ticket))
			{
				primaryCounts[group]++;
			}
		}

		foreach ((TicketMatchEntry primary, int primaryGroup, TicketMatchEntry duplicate, int duplicateGroup) in claims)
		{
			string primaryGroupName = groups[primaryGroup].Group;
			string duplicateGroupName = groups[duplicateGroup].Group;

			if (!duplicates.TryGetValue(primaryGroupName, out Dictionary<string, Dictionary<string, IReadOnlyList<TicketRecordV1>>>? byPrimary))
			{
				byPrimary = new Dictionary<string, Dictionary<string, IReadOnlyList<TicketRecordV1>>>(StringComparer.Ordinal);
				duplicates[primaryGroupName] = byPrimary;
			}

			if (!byPrimary.TryGetValue(primary.Record.Id, out Dictionary<string, IReadOnlyList<TicketRecordV1>>? byGroup))
			{
				byGroup = new Dictionary<string, IReadOnlyList<TicketRecordV1>>(StringComparer.Ordinal);
				byPrimary[primary.Record.Id] = byGroup;
			}

			if (!byGroup.TryGetValue(duplicateGroupName, out IReadOnlyList<TicketRecordV1>? list))
			{
				list = new List<TicketRecordV1>();
				byGroup[duplicateGroupName] = list;
			}

			((List<TicketRecordV1>)list).Add(duplicate.Record);
			reported[primary.Record.Id] = primary.Record;
			duplicateCounts[duplicateGroup]++;
			if (counted.Add(primary))
			{
				primaryCounts[primaryGroup]++;
			}
		}

		return new TicketMatchResult(duplicates, reported, primaryCounts, duplicateCounts, comparisons, truncated);
	}
}
