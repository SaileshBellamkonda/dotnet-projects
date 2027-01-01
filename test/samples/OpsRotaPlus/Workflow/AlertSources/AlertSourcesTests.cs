// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

namespace GoldBull.OpsRotaPlus.Workflow.AlertSources;

/// <summary>The example payloads of the sample, delivered to it as the two sources would.</summary>
[Trait("Category", "Docker")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AlertSourcesTests
{
	private static CancellationToken Token => TestContext.Current.CancellationToken;

	[Fact]
	public async Task Deliveries_AreRouted_KeptAsOneAlert_Resolved_AndPageTheGroupOnCall()
	{
		DockerEngineStatus engine = await DockerEngineProbe.CheckAsync(Token);
		if (!engine.IsAvailable)
		{
			Assert.Skip(engine.Reason ?? "No Docker engine is reachable.");
		}

		string token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
		string secret = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
		Environment.SetEnvironmentVariable(Program.ALERTMANAGER_TOKEN, token);
		Environment.SetEnvironmentVariable(Program.GRAFANA_SECRET, secret);

		string address = $"http://127.0.0.1:{FreePort()}";
		await using AlertSourcesInstance host = await Program.StartAsync(
			["--environment=Development", $"--Sample:Url={address}", "--Sample:LevelDelaySeconds=1", "--Sample:PostgreSql:ConnectionString="], Token);
		using HttpClient client = new() { BaseAddress = new Uri(address) };

		// Routed by the team label, and the group on call is texted by the escalation.
		Assert.Equal(HttpStatusCode.Accepted, await AlertmanagerAsync(client, token, "alertmanager-firing.json"));
		AlertLine alert = Assert.Single(await WaitForAsync(client, static alerts => alerts.Length == 1));
		Assert.Equal(new AlertLine("Database on call", "Open", "Critical", "DiskFull", 1), alert);
		SentSms page = Assert.Single(await WaitForSmsAsync(client, count: 1));
		Assert.Equal(SampleRota.DATABASE_PHONE, page.To);

		// A second host in the same group stays the same alert, and pages nobody again.
		Assert.Equal(HttpStatusCode.Accepted, await AlertmanagerAsync(client, token, "alertmanager-firing-again.json"));
		alert = Assert.Single(await WaitForAsync(client, static alerts => alerts is [{ Members: 2 }]));

		// The source says it is over.
		Assert.Equal(HttpStatusCode.Accepted, await AlertmanagerAsync(client, token, "alertmanager-resolved.json"));
		await WaitForAsync(client, static alerts => alerts is [{ Status: "Resolved" }]);

		// Grafana signs its deliveries. One that no rule matches goes to the platform.
		Assert.Equal(HttpStatusCode.Accepted, await GrafanaAsync(client, secret, "grafana-firing.json"));
		AlertLine[] all = await WaitForAsync(client, static alerts => alerts.Length == 2);
		Assert.Contains(new AlertLine("Platform on call", "Open", "High", "HighErrorRate", 1), all);
		SentSms[] pages = await WaitForSmsAsync(client, count: 2);
		Assert.Equal(SampleRota.PLATFORM_PHONE, pages[^1].To);

		// A wrong token or signature is refused.
		Assert.Equal(HttpStatusCode.Unauthorized, await AlertmanagerAsync(client, "not-the-token", "alertmanager-firing.json"));
		Assert.Equal(HttpStatusCode.Unauthorized, await GrafanaAsync(client, "not-the-secret", "grafana-firing.json"));
	}

	private static async Task<HttpStatusCode> AlertmanagerAsync(HttpClient client, string token, string payload)
	{
		using HttpRequestMessage request = await RequestAsync("alertmanager", payload);
		request.Headers.Authorization = new("Bearer", token);
		using HttpResponseMessage response = await client.SendAsync(request, Token);
		return response.StatusCode;
	}

	private static async Task<HttpStatusCode> GrafanaAsync(HttpClient client, string secret, string payload)
	{
		using HttpRequestMessage request = await RequestAsync("grafana", payload);
		string body = await request.Content!.ReadAsStringAsync(Token);
		string timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
		byte[] signature = HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes($"{timestamp}:{body}"));
		request.Headers.Add("X-Grafana-Alerting-Timestamp", timestamp);
		request.Headers.Add("X-Grafana-Alerting-Signature", Convert.ToHexStringLower(signature));
		using HttpResponseMessage response = await client.SendAsync(request, Token);
		return response.StatusCode;
	}

	private static async Task<HttpRequestMessage> RequestAsync(string hook, string payload)
	{
		string body = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "payloads", payload), Token);
		return new HttpRequestMessage(HttpMethod.Post, new Uri($"/v1/api/alertsources/webhooks/{hook}", UriKind.Relative))
		{
			Content = new StringContent(body, Encoding.UTF8, "application/json"),
		};
	}

	private static Task<AlertLine[]> WaitForAsync(HttpClient client, Func<AlertLine[], bool> holds)
		=> PollAsync(client, "/alerts", holds);

	private static Task<SentSms[]> WaitForSmsAsync(HttpClient client, int count)
		=> PollAsync<SentSms>(client, "/sent", messages => messages.Length >= count);

	private static async Task<T[]> PollAsync<T>(HttpClient client, string path, Func<T[], bool> holds)
	{
		T[] items = [];
		for (int attempt = 0; attempt < 300; attempt++)
		{
			items = (await client.GetFromJsonAsync<T[]>(new Uri(path, UriKind.Relative), Token))!;
			if (holds(items))
			{
				return items;
			}

			await Task.Delay(TimeSpan.FromMilliseconds(100), Token);
		}

		Assert.Fail($"{path} did not reach the expected state: {string.Join("; ", items)}");
		return items;
	}

	private static int FreePort()
	{
		using TcpListener listener = new(IPAddress.Loopback, 0);
		listener.Start();
		return ((IPEndPoint)listener.LocalEndpoint).Port;
	}
}
