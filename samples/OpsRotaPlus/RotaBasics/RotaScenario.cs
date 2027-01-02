// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.RotaBasics;

/// <summary>A day of a small rota.</summary>
internal static class RotaScenario
{
	/// <summary>Writes the rota and asks who is on call.</summary>
	/// <param name="data">The data operations.</param>
	/// <param name="overrides">The override store.</param>
	/// <param name="output">Where the sample tells what it does.</param>
	/// <param name="now">The moment the day starts at, in UTC.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns what was found.</returns>
	public static async Task<RotaBasicsReport> RunAsync(
		IOpsRotaPlusDataOperations data, IOpsRotaPlusOverrideStore overrides, TextWriter output, DateTime now, CancellationToken cancellationToken = default)
	{
		// Names are unique in the database, so each run takes a suffix of its own.
		string run = Guid.NewGuid().ToString("N")[..8];

		Dictionary<Guid, string> names = [];
		Guid asha = await AddPersonAsync("Asha Rao", "asha").ConfigureAwait(false);
		Guid ben = await AddPersonAsync("Ben Okafor", "ben").ConfigureAwait(false);
		Guid chidi = await AddPersonAsync("Chidi Eze", "chidi").ConfigureAwait(false);

		// A group says who belongs to a team. An assignment group is a queue with a rota.
		Guid team = await data.CreateGroupAsync(new GroupCreateRequest { Name = $"Platform team {run}" }, cancellationToken).ConfigureAwait(false);
		foreach (Guid person in names.Keys)
		{
			await data.AddUserToGroupAsync(person, team, cancellationToken).ConfigureAwait(false);
		}

		Guid queue = await data.CreateAssignmentGroupAsync(
			new AssignmentGroupCreateRequest { GroupId = $"platform-{run}", GroupName = $"Platform on call {run}" },
			cancellationToken).ConfigureAwait(false);

		IReadOnlyList<User> members = await data.GetActiveUsersInGroupAsync(team, cancellationToken).ConfigureAwait(false);
		string[] memberNames = [.. members.Select(member => names[member.Id]).Order(StringComparer.Ordinal)];
		await output.WriteLineAsync($"The team: {string.Join(", ", memberNames)}").ConfigureAwait(false);

		// Day shift: Asha first, Ben behind them with a lower priority. Night shift: Chidi.
		await AddShiftAsync(asha, -1, 8, priority: 2).ConfigureAwait(false);
		await AddShiftAsync(ben, -1, 8, priority: 1).ConfigureAwait(false);
		await AddShiftAsync(chidi, 8, 16, priority: 2).ConfigureAwait(false);

		List<OnCallAnswer> answers = [];
		await AskAsync("the day shift, the higher priority of two", 1).ConfigureAwait(false);

		Guid cover = await overrides.CreateAsync(
			new OnCallOverrideCreateRequest
			{
				AssignmentGroupId = queue,
				ReplacedUserId = asha,
				UserId = ben,
				StartTime = now.AddHours(2),
				EndTime = now.AddHours(4),
				Reason = "Asha is at an appointment.",
			},
			cancellationToken).ConfigureAwait(false);

		await AskAsync("Ben Okafor covers Asha Rao", 3).ConfigureAwait(false);
		await AskAsync("the override is over", 5).ConfigureAwait(false);
		await AskAsync("the night shift", 9).ConfigureAwait(false);

		await overrides.CancelAsync(cover, cancellationToken).ConfigureAwait(false);
		await AskAsync("the override cancelled", 3).ConfigureAwait(false);

		return new RotaBasicsReport(memberNames, answers);

		async Task<Guid> AddPersonAsync(string name, string login)
		{
			Guid id = await data.CreateUserAsync(
				new UserCreateRequest { UserId = $"{login}-{run}", FullName = name, Email = $"{login}-{run}@example.invalid" },
				cancellationToken).ConfigureAwait(false);
			names.Add(id, name);
			return id;
		}

		Task<Guid> AddShiftAsync(Guid person, int fromHour, int toHour, int priority) => data.CreateShiftRosterAsync(
			new ShiftRosterCreateRequest
			{
				AssignmentGroupId = queue,
				UserId = person,
				StartTime = now.AddHours(fromHour),
				EndTime = now.AddHours(toHour),
				Priority = priority,
			},
			cancellationToken);

		async Task AskAsync(string moment, int hour)
		{
			DateTime at = now.AddHours(hour);
			IReadOnlyList<Guid> onCall = await overrides.GetOnCallAsync(queue, at, cancellationToken).ConfigureAwait(false);
			OnCallAnswer answer = new(moment, at, [.. onCall.Select(id => names[id])]);
			answers.Add(answer);

			await output.WriteLineAsync($"{at:HH:mm} UTC, {moment}: {string.Join(", ", answer.Names)}").ConfigureAwait(false);
		}
	}
}
