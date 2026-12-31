// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Api.Internal;

// One person on call at one instant, with what puts them there.
internal readonly record struct OnCallReason(Guid UserId, ShiftRoster? Shift, OnCallOverride? Override);

// A stretch of time in which one person is on call for one reason.
internal sealed record OnCallStretch(Guid AssignmentGroupId, Guid UserId, DateTime Start, DateTime End, ShiftRoster? Shift, OnCallOverride? Override);

// The rules of opsrotaplus.fn_on_call_candidates over rows that are already read, so that a period needs no query per
// instant. That function stays the authority: a change to it has to be made here too, and a test against a database
// compares the two.
internal static class RotaSchedule
{
	public static IReadOnlyList<OnCallReason> At(
		DateTime instant,
		IReadOnlyList<ShiftRoster> shifts,
		IReadOnlyList<OnCallOverride> overrides,
		IReadOnlySet<Guid> inactive)
	{
		List<OnCallOverride> inForce = [.. overrides
			.Where(item => item.CancelledAt is null && item.StartTime <= instant && item.EndTime > instant && !inactive.Contains(item.UserId))
			.OrderBy(static item => item.StartTime)
			.ThenBy(static item => item.Id)];

		IEnumerable<OnCallReason> reasons = inForce
			.Where(static item => item.ReplacedUserId is null)
			.Select(static item => new OnCallReason(item.UserId, null, item));

		if (!reasons.Any())
		{
			List<ShiftRoster> onShift = [.. shifts.Where(shift => shift.StartTime <= instant && shift.EndTime > instant && !inactive.Contains(shift.UserId))];

			if (onShift.Count == 0)
			{
				return [];
			}

			int top = onShift.Max(static shift => shift.Priority);
			reasons = onShift
				.Where(shift => shift.Priority == top)
				.OrderBy(static shift => shift.StartTime)
				.ThenBy(static shift => shift.Id)
				.Select(shift => inForce.FirstOrDefault(item => item.ReplacedUserId == shift.UserId) is { } handOver
					? new OnCallReason(handOver.UserId, shift, handOver)
					: new OnCallReason(shift.UserId, shift, null));
		}

		// One entry per person; a hand-over is shown rather than a shift of their own.
		return [.. reasons
			.GroupBy(static reason => reason.UserId)
			.Select(static same => same.OrderBy(static reason => reason.Override is null).First())
			.OrderBy(static reason => reason.UserId)];
	}

	// Every stretch that touches the period, not cut at its edges. The rows have to hold everything that overlaps the
	// shifts and overrides of the period, or the ends of a stretch come out wrong.
	public static IReadOnlyList<OnCallStretch> Between(
		Guid assignmentGroupId,
		DateTime from,
		DateTime to,
		IReadOnlyList<ShiftRoster> shifts,
		IReadOnlyList<OnCallOverride> overrides,
		IReadOnlySet<Guid> inactive)
	{
		DateTime[] edges = [.. shifts.SelectMany(static shift => new[] { shift.StartTime, shift.EndTime })
			.Concat(overrides.SelectMany(static item => new[] { item.StartTime, item.EndTime }))
			.Distinct()
			.Order()];
		Dictionary<(Guid UserId, Guid Source), OnCallStretch> open = [];
		List<OnCallStretch> stretches = [];

		for (int index = 0; index + 1 < edges.Length; index++)
		{
			foreach (OnCallReason reason in At(edges[index], shifts, overrides, inactive))
			{
				(Guid, Guid) key = (reason.UserId, reason.Override?.Id ?? reason.Shift!.Id);

				if (open.TryGetValue(key, out OnCallStretch? stretch))
				{
					if (stretch.End == edges[index])
					{
						open[key] = stretch with { End = edges[index + 1] };
						continue;
					}

					stretches.Add(stretch);
				}

				open[key] = new OnCallStretch(assignmentGroupId, reason.UserId, edges[index], edges[index + 1], reason.Shift, reason.Override);
			}
		}

		stretches.AddRange(open.Values);

		return [.. stretches
			.Where(stretch => stretch.Start < to && stretch.End > from)
			.OrderBy(static stretch => stretch.Start)
			.ThenBy(static stretch => stretch.UserId)];
	}

	// Reads what the stretches of a period depend on and computes them.
	public static async Task<IReadOnlyList<OnCallStretch>> LoadAsync(
		Guid assignmentGroupId,
		DateTime from,
		DateTime to,
		IOpsRotaPlusDataOperations data,
		IOpsRotaPlusOverrideStore overrides,
		CancellationToken cancellationToken)
	{
		(IReadOnlyList<ShiftRoster> shifts, IReadOnlyList<OnCallOverride> handOvers) = await ReadAsync(from, to).ConfigureAwait(false);

		// A row that reaches past the period depends on rows out there, so those are read as well.
		DateTime first = shifts.Select(static shift => shift.StartTime).Concat(handOvers.Select(static item => item.StartTime)).Append(from).Min();
		DateTime last = shifts.Select(static shift => shift.EndTime).Concat(handOvers.Select(static item => item.EndTime)).Append(to).Max();

		if (first < from || last > to)
		{
			(shifts, handOvers) = await ReadAsync(first, last).ConfigureAwait(false);
		}

		IReadOnlySet<Guid> inactive = await InactiveAsync(
			data, shifts.Select(static shift => shift.UserId).Concat(handOvers.Select(static item => item.UserId)), cancellationToken).ConfigureAwait(false);

		return Between(assignmentGroupId, from, to, shifts, handOvers, inactive);

		async Task<(IReadOnlyList<ShiftRoster>, IReadOnlyList<OnCallOverride>)> ReadAsync(DateTime start, DateTime end)
			=> (await data.GetShiftRostersByAssignmentGroupAsync(assignmentGroupId, start, end, cancellationToken).ConfigureAwait(false),
				await overrides.ListAsync(start, end, assignmentGroupId, cancellationToken: cancellationToken).ConfigureAwait(false));
	}

	// The people among these who are switched off.
	public static async Task<IReadOnlySet<Guid>> InactiveAsync(IOpsRotaPlusDataOperations data, IEnumerable<Guid> userIds, CancellationToken cancellationToken)
	{
		Guid[] ids = [.. userIds.Distinct()];

		if (ids.Length == 0)
		{
			return new HashSet<Guid>();
		}

		IReadOnlyList<User> users = await data.GetUsersByIdsAsync(ids, cancellationToken).ConfigureAwait(false);

		return users.Where(static user => !user.IsActive).Select(static user => user.Id).ToHashSet();
	}
}
