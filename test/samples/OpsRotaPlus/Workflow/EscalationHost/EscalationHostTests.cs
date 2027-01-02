// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;

namespace GoldBull.OpsRotaPlus.Workflow.EscalationHost;

/// <summary>An alert through the levels of the running sample.</summary>
[Trait("Category", "Docker")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class EscalationHostTests
{
	private const int DELAY_SECONDS = 3;

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	[Fact]
	public async Task ALevelAfterAnother_UntilSomebodyAcknowledges()
	{
		DockerEngineStatus engine = await DockerEngineProbe.CheckAsync(Token);
		if (!engine.IsAvailable)
		{
			Assert.Skip(engine.Reason ?? "No Docker engine is reachable.");
		}

		string address = $"http://127.0.0.1:{FreePort()}";
		await using EscalationHostInstance host = await Program.StartAsync(
			[$"--Sample:Url={address}", $"--Sample:LevelDelaySeconds={DELAY_SECONDS}", "--Sample:PostgreSql:ConnectionString="], Token);
		using HttpClient client = new() { BaseAddress = new Uri(address) };

		// Nobody acknowledges the first alert: the person on call is paged, then the team's channel.
		AlertView unanswered = await OpenAsync(client, "disk-full:web-1", "Disk almost full on web-1");
		IReadOnlyList<ReceivedMessage> messages = await InboxAsync(client, count: 2);

		Assert.Equal(
			[("sms", SampleRota.ON_CALL_PHONE), ("chat", SampleRota.TEAM_CHANNEL)],
			messages.Select(static message => (message.Channel, message.To)));
		Assert.All(messages, static message => Assert.Contains("Disk almost full on web-1", message.Text, StringComparison.Ordinal));
		AlertView view = await WaitForStatusAsync(client, unanswered.Id, "Unacknowledged");
		Assert.Equal(2, view.History.Count(static kind => kind == "Notified"));

		// The second is acknowledged after the first level, and the team is left alone.
		AlertView answered = await OpenAsync(client, "disk-full:web-2", "Disk almost full on web-2");
		await InboxAsync(client, count: 3);
		using HttpResponseMessage acknowledged = await client.PostAsync(new Uri($"/alerts/{answered.Id}/acknowledge", UriKind.Relative), content: null, Token);
		Assert.Equal(HttpStatusCode.OK, acknowledged.StatusCode);

		await Task.Delay(TimeSpan.FromSeconds((3 * DELAY_SECONDS) + 2), Token);

		Assert.Equal(3, (await InboxAsync(client, count: 3)).Count);
		view = await WaitForStatusAsync(client, answered.Id, "Acknowledged");
		Assert.Contains("Acknowledged", view.History);
	}

	private static async Task<AlertView> OpenAsync(HttpClient client, string dedupKey, string title)
	{
		using HttpResponseMessage response = await client.PostAsJsonAsync(new Uri("/alerts", UriKind.Relative), new NewAlert(dedupKey, title), Token);
		response.EnsureSuccessStatusCode();
		return (await response.Content.ReadFromJsonAsync<AlertView>(Token))!;
	}

	private static async Task<IReadOnlyList<ReceivedMessage>> InboxAsync(HttpClient client, int count)
	{
		for (int attempt = 0; attempt < 600; attempt++)
		{
			ReceivedMessage[] messages = (await client.GetFromJsonAsync<ReceivedMessage[]>(new Uri("/inbox", UriKind.Relative), Token))!;
			if (messages.Length >= count)
			{
				return messages;
			}

			await Task.Delay(TimeSpan.FromMilliseconds(100), Token);
		}

		Assert.Fail($"The receiver did not get {count} messages within a minute.");
		return [];
	}

	private static async Task<AlertView> WaitForStatusAsync(HttpClient client, Guid id, string status)
	{
		AlertView view = (await client.GetFromJsonAsync<AlertView>(new Uri($"/alerts/{id}", UriKind.Relative), Token))!;
		for (int attempt = 0; attempt < 600 && view.Status != status; attempt++)
		{
			await Task.Delay(TimeSpan.FromMilliseconds(100), Token);
			view = (await client.GetFromJsonAsync<AlertView>(new Uri($"/alerts/{id}", UriKind.Relative), Token))!;
		}

		Assert.Equal(status, view.Status);
		return view;
	}

	private static int FreePort()
	{
		using TcpListener listener = new(IPAddress.Loopback, 0);
		listener.Start();
		return ((IPEndPoint)listener.LocalEndpoint).Port;
	}
}
