// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.ServiceNow.Workflow.Internal;

namespace GoldBull.ServiceNow.Workflow.Steps;

public sealed partial class ServiceNowTicketDedupRegistrationTests
{
	#region What reaches the Table API client

	/// <summary>
	/// Verifies that the named HTTP client is the one the steps send through: a request goes to the client called <c>httpClientName</c>,
	/// not to one named after the service key.
	/// </summary>
	[Fact]
	public async Task AddITSMServiceNowTicketDedupSteps_WithAnHttpClientName_SendsThroughThatClient()
	{
		// Arrange
		using StubServiceNowHandler named = new(_ => ServiceNowRows.Result());
		using StubServiceNowHandler byKey = new(_ => ServiceNowRows.Result());
		ServiceCollection services = CreateServices();
		services.AddHttpClient("snow-http", client => client.BaseAddress = new Uri("https://named.service-now.com"))
				.ConfigurePrimaryHttpMessageHandler(() => named);
		services.AddHttpClient("snow-key", client => client.BaseAddress = new Uri("https://by-key.service-now.com"))
				.ConfigurePrimaryHttpMessageHandler(() => byKey);
		services.AddWorkflowWorker(builder => builder.AddITSMServiceNowTicketDedupSteps(tableApiClientServiceKey: "snow-key", httpClientName: "snow-http"));
		await using ServiceProvider provider = services.BuildServiceProvider(validateScopes: true);
		ITicketDedupSteps steps = provider.GetRequiredService<ITicketDedupSteps>();

		// Act
		await steps.FindDuplicatesV1Async(FindRequest(), TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal("named.service-now.com", Assert.Single(named.Requests).Uri.Host);
		Assert.Empty(byKey.Requests);
		Assert.Equal(1, Count(services, typeof(IServiceNowTableApiClient), "snow-key"));
	}

	/// <summary>
	/// Verifies that without an HTTP client name the client named after the service key is used.
	/// </summary>
	[Fact]
	public async Task AddITSMServiceNowTicketDedupSteps_WithoutAnHttpClientName_SendsThroughTheClientNamedAfterTheKey()
	{
		// Arrange
		using StubServiceNowHandler stub = new(_ => ServiceNowRows.Result());
		ServiceCollection services = CreateServices();
		services.AddHttpClient("snow-key", client => client.BaseAddress = new Uri("https://by-key.service-now.com"))
				.ConfigurePrimaryHttpMessageHandler(() => stub);
		services.AddWorkflowWorker(builder => builder.AddITSMServiceNowTicketDedupSteps(tableApiClientServiceKey: "snow-key"));
		await using ServiceProvider provider = services.BuildServiceProvider(validateScopes: true);
		ITicketDedupSteps steps = provider.GetRequiredService<ITicketDedupSteps>();

		// Act
		await steps.FindDuplicatesV1Async(FindRequest(), TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal("by-key.service-now.com", Assert.Single(stub.Requests).Uri.Host);
	}

	/// <summary>
	/// Verifies that the Refit settings reach the Table API client: a content serializer in them reads the answer.
	/// </summary>
	[Fact]
	public async Task AddITSMServiceNowTicketDedupSteps_WithRefitSettings_UsesThemForTheClient()
	{
		// Arrange
		CountingContentSerializer serializer = new(new RefitSettings().ContentSerializer);
		RefitSettings settings = new() { ContentSerializer = serializer };
		using StubServiceNowHandler stub = new(_ => ServiceNowRows.Result(ServiceNowRows.Ticket(1, "disk full")));
		ServiceCollection services = CreateServices();
		services.AddHttpClient("ServiceNow", client => client.BaseAddress = new Uri("https://example.service-now.com"))
				.ConfigurePrimaryHttpMessageHandler(() => stub);
		services.AddWorkflowWorker(builder => builder.AddITSMServiceNowTicketDedupSteps(settings: settings));
		await using ServiceProvider provider = services.BuildServiceProvider(validateScopes: true);
		ITicketDedupSteps steps = provider.GetRequiredService<ITicketDedupSteps>();

		// Act
		TicketDuplicateFindResultV1 result = await steps.FindDuplicatesV1Async(FindRequest(), TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(1, Assert.Single(result.Groups).Fetched);
		Assert.True(serializer.Reads > 0);
	}

	/// <summary>
	/// Verifies that the default settings are used when none are passed: the same call reads the answer without a custom serializer.
	/// </summary>
	[Fact]
	public async Task AddITSMServiceNowTicketDedupSteps_WithoutRefitSettings_ReadsTheAnswerWithTheDefaults()
	{
		// Arrange
		using StubServiceNowHandler stub = new(_ => ServiceNowRows.Result(ServiceNowRows.Ticket(1, "disk full")));
		ServiceCollection services = CreateServices();
		services.AddHttpClient("ServiceNow", client => client.BaseAddress = new Uri("https://example.service-now.com"))
				.ConfigurePrimaryHttpMessageHandler(() => stub);
		services.AddWorkflowWorker(builder => builder.AddITSMServiceNowTicketDedupSteps());
		await using ServiceProvider provider = services.BuildServiceProvider(validateScopes: true);
		ITicketDedupSteps steps = provider.GetRequiredService<ITicketDedupSteps>();

		// Act
		TicketDuplicateFindResultV1 result = await steps.FindDuplicatesV1Async(FindRequest(), TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(1, Assert.Single(result.Groups).Fetched);
	}

	#endregion
}
