// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Http.Resilience;

namespace GoldBull.ServiceNow.Workflow.Steps;

/// <summary>
/// Verifies that the V2 steps of <see cref="IServiceNowTableApiSteps"/>, which call the generic methods of the Table API client, receive the
/// record itself: the real keyed Refit client and its real response transformer run over a stub handler, only the network is replaced.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ServiceNowTableApiStepsEnvelopeTests
{
	private const string CLIENT_KEY = "ServiceNow";

	/// <summary>
	/// Verifies <c>CreateV2Async</c> returns the DTO filled from the <c>result</c> object of ServiceNow's answer, not an empty DTO read from the envelope.
	/// </summary>
	[Fact]
	public async Task CreateV2Async_ReturnsTheRecordInsideTheResultEnvelope()
	{
		// Arrange
		using StubServiceNowHandler handler = new(_ => StubServiceNowHandler.Json(HttpStatusCode.Created, """{"result":{"sys_id":"abc","number":"INC0010001","short_description":"printer on fire"}}"""));
		ServiceCollection services = new();
		services.AddHttpClient(CLIENT_KEY, client => client.BaseAddress = new Uri("https://example.service-now.com"))
				.ConfigurePrimaryHttpMessageHandler(() => handler);
		services.AddWorkflowWorker(builder => builder.AddITSMServiceNowTableApiSteps(tableApiClientServiceKey: CLIENT_KEY));
		services.Configure<HttpRetryStrategyOptions>(CLIENT_KEY, options => options.ShouldHandle = static _ => ValueTask.FromResult(false));
		await using ServiceProvider provider = services.BuildServiceProvider();
		IServiceNowTableApiSteps steps = provider.GetRequiredService<IServiceNowTableApiSteps>();

		// Act
		StepResponse<CreatedIncident> response = await steps.CreateV2Async<NewIncident, CreatedIncident>("incident", new NewIncident { ShortDescription = "printer on fire" }, cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(StepCode.Success, response.Code);
		Assert.NotNull(response.Data);
		Assert.Equal("abc", response.Data.SysId);
		Assert.Equal("INC0010001", response.Data.Number);
		Assert.Equal("printer on fire", response.Data.ShortDescription);
		RecordedRequest call = Assert.Single(handler.Requests);
		Assert.Equal(HttpMethod.Post, call.Method);
		Assert.Equal("/api/now/table/incident", call.Uri.AbsolutePath);
	}

	/// <summary>
	/// The request DTO of the test.
	/// </summary>
	private sealed class NewIncident
	{
		[JsonPropertyName("short_description")]
		public string? ShortDescription { get; set; }
	}

	/// <summary>
	/// The response DTO of the test.
	/// </summary>
	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Instantiated by System.Text.Json when a response is deserialized.")]
	private sealed class CreatedIncident
	{
		[JsonPropertyName("sys_id")]
		public string? SysId { get; set; }

		[JsonPropertyName("number")]
		public string? Number { get; set; }

		[JsonPropertyName("short_description")]
		public string? ShortDescription { get; set; }
	}
}
