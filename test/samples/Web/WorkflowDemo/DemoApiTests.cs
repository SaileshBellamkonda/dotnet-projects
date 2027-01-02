// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Text.Json;

namespace GoldBull.Web.WorkflowDemo;

/// <summary>The API app on the database the demo made itself.</summary>
[Trait("Category", "Docker")]
[Collection(DemoCollection.NAME)]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DemoApiTests(DemoFixture fixture)
{
	[Fact]
	public async Task Health_IsHealthy_ForEveryStoreAndWorker()
	{
		using HttpClient client = new() { BaseAddress = fixture.Demo.ApiAddress };

		using HttpResponseMessage response = await client.GetAsync(new Uri("health", UriKind.Relative), TestContext.Current.CancellationToken);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Equal("Healthy", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
	}

	[Fact]
	public async Task HubList_NamesTheThreeHubs()
	{
		using HttpClient client = new() { BaseAddress = fixture.Demo.ApiAddress };

		using JsonDocument list = JsonDocument.Parse(await client.GetStringAsync(new Uri("v1/api/hubs", UriKind.Relative), TestContext.Current.CancellationToken));

		Assert.Equal(
			["orders", "platform", "support"],
			list.RootElement.GetProperty("hubs").EnumerateArray().Select(static hub => hub.GetProperty("name").GetString()));
	}

	[Theory]
	[InlineData("orders")]
	[InlineData("support")]
	[InlineData("platform")]
	public async Task AHub_AnswersWithTheAdministrationAndTheApprovals(string hub)
	{
		using HttpClient client = new() { BaseAddress = fixture.Demo.ApiAddress };

		using JsonDocument entry = JsonDocument.Parse(await client.GetStringAsync(new Uri($"v1/api/{hub}/", UriKind.Relative), TestContext.Current.CancellationToken));

		JsonElement features = entry.RootElement.GetProperty("features");
		Assert.True(features.GetProperty("admin").GetBoolean());
		Assert.True(features.GetProperty("approvals").GetBoolean());
		Assert.True(features.GetProperty("workflow.schedules").GetBoolean());
		Assert.True(features.GetProperty("workflow.limits").GetBoolean());
	}
}
