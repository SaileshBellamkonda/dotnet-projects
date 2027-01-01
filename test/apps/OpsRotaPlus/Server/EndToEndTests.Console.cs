// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;

using GoldBull.OpsRotaPlus;
using GoldBull.OpsRotaPlus.Api.Client;
using GoldBull.OpsRotaPlus.Notifications;
using GoldBull.OpsRotaPlus.Store;

using Microsoft.Extensions.Logging;

namespace GoldBull.Apps.OpsRotaPlus.Server;

public sealed partial class EndToEndTests
{
	[Fact]
	public async Task AHandOverAndACalendarFeed_WorkThroughTheHost_AndTheFeedTokenIsWrittenNowhere()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		RecordingEmail email = new();
		using Telemetry telemetry = new();
		await using TestSignIn signIn = new();
		signIn.Provider.Subject = "ada";
		await using ServiceHost host = await ServiceHost.StartAsync(
			database,
			settings =>
			{
				signIn.Configure(settings);
				settings["https_port"] = "443";
				settings["OpsRotaPlus:Api:PublicBaseAddress"] = "https://oncall.example.test";
				settings["Logging:LogLevel:Default"] = "Trace";
				settings["Logging:LogLevel:Microsoft.AspNetCore"] = "Trace";
				settings["Logging:Capture:LogLevel:Default"] = "Trace";
				settings["Logging:Capture:LogLevel:Microsoft.AspNetCore.Hosting.Diagnostics"] = "Trace";
			},
			services =>
			{
				signIn.Configure(services);
				services.AddSingleton<IOpsRotaPlusEmailNotificationService>(email)
					.AddSingleton<ILoggerProvider>(telemetry)
					.AddSingleton<IStartupFilter, PathTagging>();
			});
		Guid newOnCall = await host.Services.GetRequiredService<IOpsRotaPlusDataOperations>()
			.CreateUserAsync(new UserCreateRequest { UserId = "bob", Email = "bob@example.test" }, cancellationToken);
		host.Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", await signIn.TokenAsync());

		// The person who takes over hears of it, and the override says who recorded it.
		using HttpResponseMessage handedOver = await host.Client.PostAsJsonAsync(
			new Uri("/opsrotaplus/v1/overrides", UriKind.Relative),
			new CreateOverrideRequest
			{
				AssignmentGroupId = host.AssignmentGroupId,
				UserId = newOnCall,
				StartTime = DateTimeOffset.UtcNow,
				EndTime = DateTimeOffset.UtcNow.AddHours(1),
			},
			cancellationToken);
		Assert.Equal(HttpStatusCode.Created, handedOver.StatusCode);
		(string To, string Subject, string Body) told = await ServiceHost.WaitForAsync(
			() => Task.FromResult(email.Sent.FirstOrDefault()), static sent => sent.Body is not null);
		Assert.Equal("bob@example.test", told.To);
		OverrideResponse? stored = await host.Client.GetFromJsonAsync<OverrideResponse>(
			new Uri("/opsrotaplus/v1/overrides/" + (await handedOver.Content.ReadFromJsonAsync<CreatedResponse>(cancellationToken))!.Id, UriKind.Relative),
			cancellationToken);
		Assert.Equal("ada", stored!.CreatedBy);

		using HttpResponseMessage created = await host.Client.PostAsJsonAsync(
			new Uri("/opsrotaplus/v1/calendar-feeds", UriKind.Relative),
			new CreateCalendarFeedRequest { SubjectKind = "user", SubjectId = host.UserId },
			cancellationToken);
		Assert.Equal(HttpStatusCode.Created, created.StatusCode);
		Uri address = (await created.Content.ReadFromJsonAsync<CreatedCalendarFeedResponse>(cancellationToken))!.Address;
		string feedToken = address.Segments[^1][..^".ics".Length];

		// A calendar application sends no token and no cookie.
		using HttpClient calendar = host.Factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
		using HttpResponseMessage feed = await calendar.GetAsync(new Uri(address.PathAndQuery, UriKind.Relative), cancellationToken);
		Assert.Equal(HttpStatusCode.OK, feed.StatusCode);
		Assert.Equal("text/calendar", feed.Content.Headers.ContentType?.MediaType);

		Assert.True(feedToken.Length > 40, "The address holds no token.");
		Assert.Contains(telemetry.Lines, static line => line.StartsWith("activity Microsoft.AspNetCore", StringComparison.Ordinal));
		Assert.DoesNotContain(telemetry.Lines, line => line.Contains(feedToken, StringComparison.OrdinalIgnoreCase));
	}
}
