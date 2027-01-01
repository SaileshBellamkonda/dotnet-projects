// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;

using GoldBull.OpsRotaPlus.Api.Client;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.OpsRotaPlus.ConsoleHost;

/// <summary>The screens, a hand-over and a calendar feed of the running sample.</summary>
[Trait("Category", "Docker")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConsoleHostTests
{
	[Fact]
	public async Task TheScreens_ShowTheSeededRota_AHandOverTellsTheNewPerson_AndAFeedAnswersACalendar()
	{
		DockerEngineStatus engine = await DockerEngineProbe.CheckAsync(TestContext.Current.CancellationToken);
		if (!engine.IsAvailable)
		{
			Assert.Skip(engine.Reason ?? "No Docker engine is reachable.");
		}

		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		string address = $"http://127.0.0.1:{FreePort()}";

		await using ConsoleHostInstance host = await Program.StartAsync(
			["--environment=Development", $"--Sample:Url={address}", "--Sample:PostgreSql:ConnectionString="], cancellationToken);
		using HttpClient browser = new() { BaseAddress = new Uri(address) };

		// The screen is rendered with what it got from the API, signed in without a password.
		string onCall = await browser.GetStringAsync(new Uri("/opsrotaplus", UriKind.Relative), cancellationToken);
		Assert.Contains("Platform on call", onCall, StringComparison.Ordinal);

		// What makes the screens work in a browser is served too: the scripts and the style sheets of the page.
		MatchCollection assets = Regex.Matches(onCall, "<(?:script[^>]* src|link rel=\"stylesheet\"[^>]* href)=\"([^\"]+)\"");
		Assert.NotEmpty(assets);
		foreach (Match asset in assets)
		{
			using HttpResponseMessage answer = await browser.GetAsync(new Uri(asset.Groups[1].Value, UriKind.RelativeOrAbsolute), cancellationToken);
			Assert.True(answer.IsSuccessStatusCode, $"{asset.Groups[1].Value}: {answer.StatusCode}");
		}

		// Without the key that only this process knows, the API answers nobody.
		using HttpResponseMessage stranger = await browser.GetAsync(new Uri("/opsrotaplus/v1/oncall", UriKind.Relative), cancellationToken);
		Assert.Equal(HttpStatusCode.Unauthorized, stranger.StatusCode);

		using HttpClient screens = new() { BaseAddress = new Uri(address) };
		screens.DefaultRequestHeaders.Add(DevelopmentAccess.HEADER, host.Application.Services.GetRequiredService<SampleApiKey>().Value);
		IOpsRotaPlusApiClient api = OpsRotaPlusApiClientFactory.Create(screens);

		OnCallResponse mine = Assert.Single((await api.ListOnCallAsync(cancellationToken: cancellationToken)).Content!.Items);
		UserResponse asha = (await api.ListUsersAsync(cancellationToken: cancellationToken)).Content!.Items.Single(static user => user.FullName == "Asha Rao");

		// A hand-over of the developer's own shift.
		using ApiResponse<CreatedResponse> handOver = await api.CreateOverrideAsync(
			new CreateOverrideRequest
			{
				AssignmentGroupId = mine.AssignmentGroupId,
				ReplacedUserId = mine.UserId,
				UserId = asha.Id,
				StartTime = DateTimeOffset.UtcNow.AddMinutes(-1),
				EndTime = DateTimeOffset.UtcNow.AddHours(1),
				Reason = "Lunch.",
			},
			cancellationToken);
		Assert.Equal(HttpStatusCode.Created, handOver.StatusCode);
		Assert.Equal(asha.Id, Assert.Single((await api.ListOnCallAsync(cancellationToken: cancellationToken)).Content!.Items).UserId);

		ConsoleMail mail = host.Application.Services.GetRequiredService<ConsoleMail>();
		for (int attempt = 0; attempt < 300 && mail.Sent.Count == 0; attempt++)
		{
			await Task.Delay(TimeSpan.FromMilliseconds(100), cancellationToken);
		}

		Assert.Equal(asha.Email, Assert.Single(mail.Sent).To);

		// A calendar program has no sign-in: the address is the password.
		using ApiResponse<CreatedCalendarFeedResponse> feed = await api.CreateCalendarFeedAsync(
			new CreateCalendarFeedRequest { SubjectKind = "user", SubjectId = mine.UserId }, cancellationToken);
		Assert.Equal(HttpStatusCode.Created, feed.StatusCode);
		string calendar = await browser.GetStringAsync(new Uri(feed.Content!.Address.PathAndQuery, UriKind.Relative), cancellationToken);
		Assert.Contains("BEGIN:VEVENT", calendar, StringComparison.Ordinal);
	}

	private static int FreePort()
	{
		using TcpListener listener = new(IPAddress.Loopback, 0);
		listener.Start();
		return ((IPEndPoint)listener.LocalEndpoint).Port;
	}
}
