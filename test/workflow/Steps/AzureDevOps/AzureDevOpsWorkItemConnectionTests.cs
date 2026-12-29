// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Configuration;

namespace GoldBull.Workflow.Steps.AzureDevOps;

/// <summary>The work item steps over the real connection services: who the connection is, what is not sent again, and what is redacted.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AzureDevOpsWorkItemConnectionTests
{
	private static string Me => AzureDevOpsStepsServer.Reply("200 OK", AzureDevOpsItems.CONNECTION_DATA);

	private static string None => AzureDevOpsStepsServer.Reply("200 OK", AzureDevOpsItems.Found());

	private static string Created => AzureDevOpsStepsServer.Reply("200 OK", AzureDevOpsItems.WorkItem(7).ToJsonString());

	// The second run finds the item of the other identity, which it can only when it asks again who the connection is.
	[Fact]
	public async Task ACredentialOfAnotherIdentityBehindTheSameReference_IsSeen()
	{
		string other = AzureDevOpsStepsServer.Reply(
			"200 OK", AzureDevOpsItems.CONNECTION_DATA.Replace(AzureDevOpsItems.ME, AzureDevOpsItems.OTHER, StringComparison.Ordinal));
		string theirs = AzureDevOpsItems.WorkItems(AzureDevOpsItems.WorkItem(7, AzureDevOpsItems.Mark(), AzureDevOpsItems.OTHER));
		using AzureDevOpsStepsServer server = new(
			Me, None, Created, other, AzureDevOpsStepsServer.Reply("200 OK", AzureDevOpsItems.Found(7)),
			AzureDevOpsStepsServer.Reply("200 OK", theirs));
		using AzureDevOpsConnectionHost host = new(server.Address);
		await CreateAsync(host).ConfigureAwait(true);

		IConfigurationRoot configuration = (IConfigurationRoot)host.Services.GetRequiredService<IConfiguration>();
		configuration["Keys:token"] = "another-token";
		configuration.Reload();
		AzureDevOpsCreateWorkItemResultV1 result = await CreateAsync(host).ConfigureAwait(true);

		Assert.True(result.AlreadyExisted);
		Assert.Equal(2, server.Requests.Count(static request => request.StartsWith("GET /_apis/connectionData?", StringComparison.Ordinal)));
	}

	// A write is not repeated after a server error, with or without a key.
	[Fact]
	public async Task ACreateAnsweredWithAServerError_IsSentOnce()
	{
		using AzureDevOpsStepsServer server = new(Me, None, AzureDevOpsStepsServer.Reply("502 Bad Gateway", string.Empty), Created);
		using AzureDevOpsConnectionHost host = new(server.Address);

		await Assert.ThrowsAsync<StepFailureException>(() => CreateAsync(host)).ConfigureAwait(true);

		Assert.Equal(3, server.Requests.Count);
	}

	[Fact]
	public async Task ASecretInAWorkItem_IsRedactedInTheResult()
	{
		const string TOKEN = AzureDevOpsConnectionHost.TOKEN;
		JsonObject item = AzureDevOpsItems.WorkItem(7, $"ops; {TOKEN}", description: $"text {TOKEN}");
		item["fields"]!["System.Title"] = $"title {TOKEN}";
		item["fields"]!["System.State"] = TOKEN;
		item["fields"]!["System.WorkItemType"] = TOKEN;
		item["_links"]!["html"]!["href"] = $"https://dev.azure.com/{TOKEN}";
		using AzureDevOpsStepsServer server = new(AzureDevOpsStepsServer.Reply("200 OK", item.ToJsonString(), $"X-Echo: {TOKEN}"));
		using AzureDevOpsConnectionHost host = new(server.Address);

		AzureDevOpsGetWorkItemResultV1 result = await host.Services.GetRequiredService<IAzureDevOpsSteps>().GetWorkItemV1Async(
			new("azuredevops", "web", 7), AzureDevOpsStubHost.Context("AzureDevOps/GetWorkItem"), AzureDevOpsConnectionHost.Cancel)
			.ConfigureAwait(true);

		Assert.DoesNotContain(TOKEN, JsonSerializer.Serialize(result), StringComparison.Ordinal);
		Assert.Equal("title [redacted]", result.Title);
		Assert.Equal(["ops", "[redacted]"], result.Tags);
		Assert.DoesNotContain(host.Logs, static entry => entry.Contains(TOKEN, StringComparison.Ordinal));
	}

	private static Task<AzureDevOpsCreateWorkItemResultV1> CreateAsync(AzureDevOpsConnectionHost host)
		=> host.Services.GetRequiredService<IAzureDevOpsSteps>().CreateWorkItemV1Async(
			new("azuredevops", "web", "Task", "Found a bug", IdempotencyKey: AzureDevOpsItems.KEY),
			AzureDevOpsStubHost.Context("AzureDevOps/CreateWorkItem"), AzureDevOpsConnectionHost.Cancel);
}
