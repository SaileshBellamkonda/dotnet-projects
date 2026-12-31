// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Limits;

using Microsoft.AspNetCore.Mvc.Testing;

using Refit;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Drives <see cref="IWorkflowLimitApiClient"/> against the hosted limit and fairness routes, so that its contracts are
/// proven to read what the API writes, and the other way round.
/// </summary>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores",
	Justification = "Underscores improve readability in test method names.")]
public sealed class WorkflowLimitApiClientTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	[Fact]
	public async Task SetReadListAndDeleteLimit_CarryEveryMemberOfADefinition()
	{
		FakeLimitWorkflowStore store = new();
		using WorkflowApiFactory factory = new(LimitSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();
		IWorkflowLimitApiClient client = WorkflowApiClientFactory.CreateLimits(http);
		WorkflowLimitDefinitionModel definition = new()
		{
			Name = "mail",
			MaxConcurrent = 4,
			RatePermits = 10,
			RatePeriod = TimeSpan.FromMinutes(2),
			Burst = 3,
		};

		ApiResponse<string> set = await client.SetLimitAsync("default", "mail", definition, Ct).ConfigureAwait(true);
		ApiResponse<IReadOnlyList<WorkflowLimitDefinitionModel>> list = await client.ListLimitsAsync("default", Ct).ConfigureAwait(true);
		ApiResponse<WorkflowLimitStatusResponse> read = await client.GetLimitAsync("default", "mail", Ct).ConfigureAwait(true);
		ApiResponse<string> deleted = await client.DeleteLimitAsync("default", "mail", Ct).ConfigureAwait(true);
		ApiResponse<string> absent = await client.DeleteLimitAsync("default", "mail", Ct).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NoContent, set.StatusCode);
		Assert.Equivalent(definition, Assert.Single(list.Content!), strict: true);
		Assert.Equivalent(definition, read.Content!.Definition, strict: true);
		Assert.Equal("mail", Assert.Single(read.Content.Usage).Name);
		Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
		Assert.Equal(HttpStatusCode.NotFound, absent.StatusCode);
		Assert.Empty(store.Limits);
	}

	[Fact]
	public async Task ALimitWithOnlyAName_KeepsABurstOfOne()
	{
		FakeLimitWorkflowStore store = new();
		using WorkflowApiFactory factory = new(LimitSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();
		IWorkflowLimitApiClient client = WorkflowApiClientFactory.CreateLimits(http);

		ApiResponse<string> set = await client.SetLimitAsync("default", "mail", new WorkflowLimitDefinitionModel { Name = "mail" }, Ct).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NoContent, set.StatusCode);
		Assert.Equal(new WorkflowLimitDefinition { Name = "mail" }, store.Limits["mail"]);
	}

	[Fact]
	public async Task FairnessSettingsAndKeys_CarryEveryMember()
	{
		FakeLimitWorkflowStore store = new();
		using WorkflowApiFactory factory = new(LimitSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();
		IWorkflowLimitApiClient client = WorkflowApiClientFactory.CreateLimits(http);
		WorkflowFairnessSettingsModel settings = new() { Enabled = true, DefaultWeight = 5, DefaultMaxRunning = 7 };

		ApiResponse<string> set = await client.SetFairnessSettingsAsync("default", settings, Ct).ConfigureAwait(true);
		ApiResponse<WorkflowFairnessSettingsModel> read = await client.GetFairnessSettingsAsync("default", Ct).ConfigureAwait(true);
		ApiResponse<string> keySet = await client
			.SetFairnessKeyAsync("default", "tenant a", new WorkflowFairnessKeyModel { Key = "tenant a", Weight = 3, MaxRunning = 2 }, Ct)
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NoContent, set.StatusCode);
		Assert.Equivalent(settings, read.Content, strict: true);
		Assert.Equal(HttpStatusCode.NoContent, keySet.StatusCode);
		Assert.Equal(new WorkflowFairnessKey { Key = "tenant a", Weight = 3, MaxRunning = 2 }, store.Keys["tenant a"]);

		ApiResponse<string> deleted = await client.DeleteFairnessKeyAsync("default", "tenant a", Ct).ConfigureAwait(true);
		ApiResponse<string> absent = await client.DeleteFairnessKeyAsync("default", "tenant a", Ct).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
		Assert.Equal(HttpStatusCode.NotFound, absent.StatusCode);
	}

	[Fact]
	public async Task Usage_ReadsEveryMember()
	{
		DateTime oldest = new(2026, 3, 4, 5, 6, 7, DateTimeKind.Utc);
		FakeLimitWorkflowStore store = new()
		{
			LimitUsage = [new WorkflowLimitUsage { Name = "mail", Key = "k", IsDefined = false, Running = 2, Waiting = 3, OldestWaitingAt = oldest }],
			FairnessUsage = [new WorkflowFairnessUsage { Key = "tenant-a", Weight = 4, MaxRunning = 5, Running = 2, Waiting = 3, OldestWaitingAt = oldest }],
		};
		using WorkflowApiFactory factory = new(LimitSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();
		IWorkflowLimitApiClient client = WorkflowApiClientFactory.CreateLimits(http);

		ApiResponse<WorkflowLimitStatusResponse> limit = await client.GetLimitAsync("default", "mail", Ct).ConfigureAwait(true);
		ApiResponse<IReadOnlyList<WorkflowFairnessUsageResponse>> fairness = await client.GetFairnessUsageAsync("default", Ct).ConfigureAwait(true);

		// A name that has steps but no definition is what the route shows with no definition.
		Assert.Null(limit.Content!.Definition);
		Assert.Equivalent(store.LimitUsage[0], Assert.Single(limit.Content.Usage), strict: true);
		Assert.Equivalent(store.FairnessUsage[0], Assert.Single(fairness.Content!), strict: true);
	}

	[Fact]
	public async Task ARefusedDefinition_AndAStoreWithoutLimits_AreReadAsTheirStatus()
	{
		using WorkflowApiFactory factory = new(LimitSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(new FakeLimitWorkflowStore());
		using WebApplicationFactory<Program> plain = factory.WithStore(new FakeWorkflowStore());
		using HttpClient http = host.CreateClient();
		using HttpClient plainHttp = plain.CreateClient();

		ApiResponse<string> refused = await WorkflowApiClientFactory.CreateLimits(http)
			.SetLimitAsync("default", "mail", new WorkflowLimitDefinitionModel { Name = "mail", RatePermits = 1 }, Ct)
			.ConfigureAwait(true);
		ApiResponse<IReadOnlyList<WorkflowLimitDefinitionModel>> unsupported = await WorkflowApiClientFactory.CreateLimits(plainHttp)
			.ListLimitsAsync("default", Ct)
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
		Assert.Equal(HttpStatusCode.NotImplemented, unsupported.StatusCode);
	}

	[Fact]
	public void AddWorkflowLimitApiClient_RegistersTheClient()
	{
		ServiceCollection services = new();
		services.AddWorkflowLimitApiClient(new Uri("https://workflow.test"));

		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.NotNull(provider.GetRequiredService<IWorkflowLimitApiClient>());
		Assert.Null(provider.GetService<IWorkflowApiClient>());
	}

	private static Dictionary<string, string?> LimitSettings()
	{
		Dictionary<string, string?> settings = WorkflowApiFactory.UnsecuredSettings();
		settings["WorkflowApi:EnableLimits"] = "true";
		return settings;
	}
}
