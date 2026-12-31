// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Http.Json;

namespace GoldBull.OpsRotaPlus.Api;

/// <summary>
/// Proves that the schedule names at every instant the people the on-call function of the database names, which is what
/// assignment and escalation act on.
/// </summary>
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DatabaseScheduleTests(ScheduleDatabaseFixture fixture) : IClassFixture<ScheduleDatabaseFixture>
{
	[Fact]
	public async Task Schedule_AtEveryInstant_NamesWhomTheDatabaseNames()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		IServiceProvider provider = fixture.Services;
		IOpsRotaPlusDataOperations data = provider.GetRequiredService<IOpsRotaPlusDataOperations>();
		IOpsRotaPlusOverrideStore overrides = provider.GetRequiredService<IOpsRotaPlusOverrideStore>();

		Guid group = await data.CreateAssignmentGroupAsync(
			new AssignmentGroupCreateRequest { GroupId = $"schedule-{Guid.NewGuid():N}", GroupName = $"Schedule {Guid.NewGuid():N}" },
			cancellationToken).ConfigureAwait(true);
		Guid[] users = new Guid[6];

		for (int index = 0; index < users.Length; index++)
		{
			string name = Guid.NewGuid().ToString("N");
			users[index] = await data.CreateUserAsync(new UserCreateRequest { UserId = name, Email = $"{name}@example.com" }, cancellationToken).ConfigureAwait(true);
		}

		DateTime day = DateTime.SpecifyKind(DateTime.UtcNow.Date.AddDays(10), DateTimeKind.Utc);

		async Task ShiftAsync(int user, int priority, int from, int to)
			=> _ = await data.CreateShiftRosterAsync(
				new ShiftRosterCreateRequest { AssignmentGroupId = group, UserId = users[user], Priority = priority, StartTime = day.AddHours(from), EndTime = day.AddHours(to) },
				cancellationToken).ConfigureAwait(true);

		async Task OverrideAsync(int? replaced, int user, int from, int to)
			=> _ = await overrides.CreateAsync(
				new OnCallOverrideCreateRequest
				{
					AssignmentGroupId = group,
					ReplacedUserId = replaced is { } index ? users[index] : null,
					UserId = users[user],
					StartTime = day.AddHours(from),
					EndTime = day.AddHours(to)
				},
				cancellationToken).ConfigureAwait(true);

		// Users 0 and 1 share the top priority, 2 stands behind them, 5 is switched off later though it ranks highest.
		await ShiftAsync(0, 2, 0, 12).ConfigureAwait(true);
		await ShiftAsync(1, 2, 6, 18).ConfigureAwait(true);
		await ShiftAsync(2, 1, -6, 30).ConfigureAwait(true);
		await ShiftAsync(0, 3, 20, 22).ConfigureAwait(true);
		await ShiftAsync(5, 9, 0, 48).ConfigureAwait(true);

		// Of one person, of a person who is not on call then, of the whole group, and by somebody switched off later.
		await OverrideAsync(0, 3, 2, 8).ConfigureAwait(true);
		await OverrideAsync(2, 4, 4, 14).ConfigureAwait(true);
		await OverrideAsync(null, 4, 16, 17).ConfigureAwait(true);
		await OverrideAsync(1, 5, 9, 11).ConfigureAwait(true);
		Assert.True(await data.DeactivateUserAsync(users[5], cancellationToken).ConfigureAwait(true));

		using ApiHost host = await ApiHost.StartAsync(configureBuilder: builder => builder.Services.AddSingleton(data).AddSingleton(overrides)).ConfigureAwait(true);
		using HttpClient client = host.Client("alice", OpsRotaPlusApiPolicyNames.READ);
		ListResponse<ScheduleSegmentResponse>? page = await client
			.GetFromJsonAsync<ListResponse<ScheduleSegmentResponse>>(
				new Uri($"/opsrotaplus/v1/assignment-groups/{group}/schedule?from={day.AddHours(-6):yyyy-MM-ddTHH:mm:ssZ}&to={day.AddHours(48):yyyy-MM-ddTHH:mm:ssZ}", UriKind.Relative),
				cancellationToken)
			.ConfigureAwait(true);

		Assert.NotNull(page);
		Assert.NotEmpty(page.Items);

		// Every half hour, which includes each boundary and the middle of each stretch between two.
		for (DateTime instant = day.AddHours(-6); instant < day.AddHours(48); instant = instant.AddMinutes(30))
		{
			IReadOnlyList<Guid> expected = await overrides.GetOnCallAsync(group, instant, cancellationToken).ConfigureAwait(true);
			IEnumerable<Guid> actual = page.Items.Where(item => item.StartTime <= instant && item.EndTime > instant).Select(static item => item.UserId);

			Assert.True(expected.Order().SequenceEqual(actual.Order()), string.Create(CultureInfo.InvariantCulture, $"At {instant:u} the schedule differs."));
		}
	}
}
