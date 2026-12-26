// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace GoldBull.Web.WorkflowDemo;

/// <summary>
/// The demo's webhook: a delivery signed with the development secret, as <c>Send-DemoWebhook.ps1</c> signs it, opens a
/// support ticket, once. It runs on the in-memory store, so it needs no container engine.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DemoWebhookTests
{
	private const string SECRET = "a-secret-given-for-this-test-run-only";

	[Fact]
	public async Task ASignedDelivery_OpensOneSupportTicket()
	{
		DemoDatabaseSeams seams = new(
			static _ => throw new InvalidOperationException("No container may be started."),
			static (_, _) => throw new InvalidOperationException("No database may be asked."));

		RunningDemo demo = await Program.StartAsync(
			DemoFixture.Arguments($"--{DemoOptions.STORE_KEY}=InMemory", "--Demo:Seed=false", $"--{DemoWebhooks.SECRET_KEY}={SECRET}"),
			seams,
			TestContext.Current.CancellationToken);
		await using (demo.ConfigureAwait(true))
		{
			using HttpClient http = new() { BaseAddress = demo.ApiAddress };

			using HttpResponseMessage unsigned = await SendAsync(http, signature: null);
			using HttpResponseMessage first = await SendAsync(http, SECRET);
			using HttpResponseMessage again = await SendAsync(http, SECRET);

			Assert.Equal(HttpStatusCode.Unauthorized, unsigned.StatusCode);
			Assert.Equal(HttpStatusCode.Accepted, first.StatusCode);
			Assert.Equal(HttpStatusCode.OK, again.StatusCode);
			Assert.Equal(first.Headers.Location, again.Headers.Location);

			// The demo turns authorization off, so the run can be read where the answer points.
			using DemoHubDriver support = new(demo, DemoHubs.SUPPORT);
			string instanceId = Uri.UnescapeDataString(first.Headers.Location!.OriginalString.Split('/')[^1]);
			await support.UntilStageAsync(instanceId, "waiting for the event");
		}
	}

	private static async Task<HttpResponseMessage> SendAsync(HttpClient http, string? signature)
	{
		const string BODY = """{"id":"T-2001","subject":"The parcel arrived damaged"}""";
		using HttpRequestMessage request = new(HttpMethod.Post, new Uri($"v1/api/{DemoHubs.SUPPORT}/webhooks/{DemoWebhooks.TICKETS_HOOK}", UriKind.Relative))
		{
			Content = new StringContent(BODY, Encoding.UTF8, "application/json"),
		};
		if (signature is not null)
		{
			request.Headers.Add("X-Hub-Signature-256", "sha256=" + Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(signature), Encoding.UTF8.GetBytes(BODY))));
		}

		return await http.SendAsync(request, TestContext.Current.CancellationToken).ConfigureAwait(false);
	}
}
