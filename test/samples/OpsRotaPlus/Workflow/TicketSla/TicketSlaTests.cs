// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;

namespace GoldBull.OpsRotaPlus.Workflow.TicketSla;

/// <summary>The deadline of a ticket watched by the running sample.</summary>
[Trait("Category", "Docker")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TicketSlaTests
{
	private static CancellationToken Token => TestContext.Current.CancellationToken;

	[Fact]
	public async Task TheDeadlineOfATicket_RemindsTheAcknowledger_AndPagesAgainWhenItPasses()
	{
		DockerEngineStatus engine = await DockerEngineProbe.CheckAsync(Token);
		if (!engine.IsAvailable)
		{
			Assert.Skip(engine.Reason ?? "No Docker engine is reachable.");
		}

		string address = $"http://127.0.0.1:{FreePort()}";
		await using TicketSlaInstance host = await Program.StartAsync(
			[$"--Sample:Url={address}", "--Sample:LevelDelaySeconds=1", "--Sample:PostgreSql:ConnectionString="], Token);
		using HttpClient client = new() { BaseAddress = new Uri(address) };

		// Paged, acknowledged, reminded before the due time, paged again after it.
		string ticket = await OpenAsync(client, "Mail is not delivered", dueInSeconds: 12);
		await SentAsync(client, count: 1);
		await PostAsync(client, $"/tickets/{ticket}/acknowledge");

		TicketView view = await WaitForAsync(client, ticket, static view => view.History.Contains("DeadlinePassed"));
		Assert.Contains("DeadlineReminder", view.History);
		SentSms[] messages = await SentAsync(client, count: 3);
		Assert.All(messages, static message => Assert.Equal(SampleRota.ON_CALL_PHONE, message.To));
		await WaitForAsync(client, ticket, static view => view.Status is "Open" or "Unacknowledged");

		// A ticket that is closed resolves its alert.
		await PostAsync(client, $"/tickets/{ticket}/close");
		await WaitForAsync(client, ticket, static view => view.Status == "Resolved");

		// A ticket on hold keeps quiet past its due time.
		string waiting = await OpenAsync(client, "Laptop does not start", dueInSeconds: 8);
		using HttpResponseMessage held = await client.PutAsJsonAsync(
			new Uri($"/tickets/{waiting}", UriKind.Relative), new TicketChange(DueInSeconds: null, OnHold: true), Token);
		Assert.Equal(HttpStatusCode.OK, held.StatusCode);
		await PostAsync(client, $"/tickets/{waiting}/acknowledge");

		await Task.Delay(TimeSpan.FromSeconds(12), Token);

		view = await WaitForAsync(client, waiting, static view => view.Status == "Acknowledged");
		Assert.DoesNotContain("DeadlinePassed", view.History);
		Assert.DoesNotContain("DeadlineReminder", view.History);
	}

	private static async Task<string> OpenAsync(HttpClient client, string title, int dueInSeconds)
	{
		using HttpResponseMessage response = await client.PostAsJsonAsync(new Uri("/tickets", UriKind.Relative), new NewTicket(title, dueInSeconds), Token);
		response.EnsureSuccessStatusCode();
		return (await response.Content.ReadFromJsonAsync<TicketView>(Token))!.TicketId;
	}

	private static async Task PostAsync(HttpClient client, string path)
	{
		using HttpResponseMessage response = await client.PostAsync(new Uri(path, UriKind.Relative), content: null, Token);
		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
	}

	private static async Task<SentSms[]> SentAsync(HttpClient client, int count)
	{
		SentSms[] messages = [];
		for (int attempt = 0; attempt < 600 && messages.Length < count; attempt++)
		{
			await Task.Delay(TimeSpan.FromMilliseconds(100), Token);
			messages = (await client.GetFromJsonAsync<SentSms[]>(new Uri("/sent", UriKind.Relative), Token))!;
		}

		Assert.True(messages.Length >= count, $"{messages.Length} of {count} messages arrived within a minute.");
		return messages;
	}

	private static async Task<TicketView> WaitForAsync(HttpClient client, string ticket, Func<TicketView, bool> holds)
	{
		TicketView view = (await client.GetFromJsonAsync<TicketView>(new Uri($"/tickets/{ticket}", UriKind.Relative), Token))!;
		for (int attempt = 0; attempt < 600 && !holds(view); attempt++)
		{
			await Task.Delay(TimeSpan.FromMilliseconds(100), Token);
			view = (await client.GetFromJsonAsync<TicketView>(new Uri($"/tickets/{ticket}", UriKind.Relative), Token))!;
		}

		Assert.True(holds(view), $"{ticket} is {view.Status}: {string.Join(", ", view.History)}");
		return view;
	}

	private static int FreePort()
	{
		using TcpListener listener = new(IPAddress.Loopback, 0);
		listener.Start();
		return ((IPEndPoint)listener.LocalEndpoint).Port;
	}
}
