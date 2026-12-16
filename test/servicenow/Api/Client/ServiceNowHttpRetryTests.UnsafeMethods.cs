// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.ServiceNow.Api.Client.TestFixtures;

using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Options;

namespace GoldBull.ServiceNow.Api.Client;

public sealed partial class ServiceNowHttpRetryTests
{
	#region Unsafe methods

	/// <summary>
	/// Verifies an Import Set POST is never replayed after a 5xx or a timeout: the import may already have run.
	/// </summary>
	[Theory]
	[InlineData(HttpStatusCode.RequestTimeout)]
	[InlineData(HttpStatusCode.InternalServerError)]
	[InlineData(HttpStatusCode.BadGateway)]
	[InlineData(HttpStatusCode.ServiceUnavailable)]
	[InlineData(HttpStatusCode.GatewayTimeout)]
	public async Task ImportPost_IsNotRetried_WhenStatusIsTransientButNot429(HttpStatusCode status)
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(ScriptedStep.Error(status), ScriptedStep.OkImport);
		using ServiceProvider provider = BuildImport(handler);
		IServiceNowImportApiClient client = provider.GetRequiredKeyedService<IServiceNowImportApiClient>(IMPORT_KEY);

		// Act
		using ApiResponse<ServiceNowImportSetResponse> response = await client.PostAsync("u_import", new Dictionary<string, object> { ["u_name"] = "x" }, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(status, response.StatusCode);
		Assert.Equal(1, handler.CallCount);
	}

	/// <summary>
	/// Verifies a Table API POST that meets 503 is not retried.
	/// </summary>
	[Fact]
	public async Task Post_IsNotRetried_WhenServiceNowAnswers503()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(ServiceUnavailable, ScriptedStep.Ok);
		using ServiceProvider provider = BuildTable(handler);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		using ApiResponse<JsonObject> response = await client.CreateAsync<JsonObject, JsonObject>("incident", NewRecord(), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
		Assert.Equal(1, handler.CallCount);
	}

	/// <summary>
	/// Verifies a PATCH that meets 503 is not retried.
	/// </summary>
	[Fact]
	public async Task Patch_IsNotRetried_WhenServiceNowAnswers503()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(ServiceUnavailable, ScriptedStep.Ok);
		using ServiceProvider provider = BuildTable(handler);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		using ApiResponse<JsonObject> response = await client.UpdateAsync<JsonObject, JsonObject>("incident", "abc", NewRecord(), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
		Assert.Equal(1, handler.CallCount);
	}

	/// <summary>
	/// Verifies a DELETE that meets 503 is not retried.
	/// </summary>
	[Fact]
	public async Task Delete_IsNotRetried_WhenServiceNowAnswers503()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(ServiceUnavailable, ScriptedStep.Ok);
		using ServiceProvider provider = BuildTable(handler);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		using ApiResponse<JsonObject> response = await client.DeleteAsync<JsonObject>("incident", "abc", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
		Assert.Equal(1, handler.CallCount);
	}

	/// <summary>
	/// Verifies a POST whose transport fails is reported at once, with no second attempt: the request may have reached ServiceNow.
	/// </summary>
	[Fact]
	public async Task Post_IsNotRetried_WhenTheTransportFails()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(ScriptedStep.TransportFailure, ScriptedStep.Ok);
		using ServiceProvider provider = BuildTable(handler);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		using ApiResponse<JsonObject> response = await client.CreateAsync<JsonObject, JsonObject>("incident", NewRecord(), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.False(response.IsSuccessStatusCode);
		Assert.IsType<HttpRequestException>(response.Error!.InnerException);
		Assert.Equal(1, handler.CallCount);
	}

	/// <summary>
	/// Verifies a POST rejected with 429 is retried and replays the identical body: ServiceNow refused it before processing.
	/// </summary>
	[Fact]
	public async Task Post_IsRetriedWithTheSameBody_WhenServiceNowAnswers429ThenSucceeds()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(TooManyRequests, ScriptedStep.Ok);
		using ServiceProvider provider = BuildTable(handler);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		using ApiResponse<JsonObject> response = await client.CreateAsync<JsonObject, JsonObject>("incident", NewRecord(), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.True(response.IsSuccessStatusCode);
		Assert.Equal(2, handler.CallCount);
		Assert.Contains("printer on fire", handler.Requests[0].Body, StringComparison.Ordinal);
		Assert.Equal(handler.Requests[0].Body, handler.Requests[1].Body);
		Assert.All(handler.Requests, request => Assert.Equal(HttpMethod.Post, request.Method));
	}

	/// <summary>
	/// Verifies an Import Set POST rejected with 429 is retried until the retries run out: 1 attempt plus 3 retries.
	/// </summary>
	[Fact]
	public async Task ImportPost_IsRetriedUntilExhausted_WhenServiceNowKeepsAnswering429()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(TooManyRequests);
		using ServiceProvider provider = BuildImport(handler);
		IServiceNowImportApiClient client = provider.GetRequiredKeyedService<IServiceNowImportApiClient>(IMPORT_KEY);

		// Act
		using ApiResponse<ServiceNowImportSetResponse> response = await client.PostAsync("u_import", new Dictionary<string, object> { ["u_name"] = "x" }, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
		Assert.Equal(4, handler.CallCount);
	}

	/// <summary>
	/// Verifies a multipart attachment upload rejected with 429 is retried and re-sends the whole file, not an empty body.
	/// </summary>
	[Fact]
	public async Task AttachmentUpload_ReplaysTheFile_WhenServiceNowAnswers429ThenSucceeds()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(TooManyRequests, ScriptedStep.Ok);
		using ServiceProvider provider = RetryTestHost.Build(CLIENT_NAME, handler, services => services.AddServiceNowAttachmentApiClient(ATTACHMENT_KEY, CLIENT_NAME));
		IServiceNowAttachmentApiClient client = provider.GetRequiredKeyedService<IServiceNowAttachmentApiClient>(ATTACHMENT_KEY);
		using MemoryStream file = new("attachment-bytes"u8.ToArray());

		// Act
		using ApiResponse<ServiceNowAttachmentInfo> response = await client.UploadAttachmentAsync("incident", "abc", new StreamPart(file, "log.txt", "text/plain"), TestContext.Current.CancellationToken);

		// Assert
		Assert.True(response.IsSuccessStatusCode);
		Assert.Equal(2, handler.CallCount);
		Assert.All(handler.Requests, request => Assert.Contains("attachment-bytes", request.Body, StringComparison.Ordinal));
	}


	/// <summary>
	/// Verifies the documented limit of the upload retry: a stream that cannot be rewound cannot be sent a second time, so the retry of a rejected upload fails loudly with
	/// the transport's "already read" error instead of sending an empty or partial file.
	/// </summary>
	[Fact]
	public async Task AttachmentUpload_FailsLoudlyOnTheReplay_WhenTheStreamCannotBeRewound()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(TooManyRequests, ScriptedStep.Ok) { StreamsRequestContent = true };
		using ServiceProvider provider = RetryTestHost.Build(CLIENT_NAME, handler, services => services.AddServiceNowAttachmentApiClient(ATTACHMENT_KEY, CLIENT_NAME));
		IServiceNowAttachmentApiClient client = provider.GetRequiredKeyedService<IServiceNowAttachmentApiClient>(ATTACHMENT_KEY);
		using ForwardOnlyStream file = new("attachment-bytes"u8.ToArray());

		// Act
		using ApiResponse<ServiceNowAttachmentInfo> response = await client.UploadAttachmentAsync("incident", "abc", new StreamPart(file, "log.txt", "text/plain"), TestContext.Current.CancellationToken);

		// Assert
		Assert.False(response.IsSuccessStatusCode);
		Assert.IsType<InvalidOperationException>(response.Error?.InnerException);
		Assert.Equal(1, handler.CallCount);
	}

	/// <summary>
	/// Verifies that a stream that can be rewound is sent again in full, with the transport streaming the content on every attempt.
	/// </summary>
	[Fact]
	public async Task AttachmentUpload_ReplaysTheStream_WhenTheTransportStreamsAndTheStreamCanBeRewound()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(TooManyRequests, ScriptedStep.Ok) { StreamsRequestContent = true };
		using ServiceProvider provider = RetryTestHost.Build(CLIENT_NAME, handler, services => services.AddServiceNowAttachmentApiClient(ATTACHMENT_KEY, CLIENT_NAME));
		IServiceNowAttachmentApiClient client = provider.GetRequiredKeyedService<IServiceNowAttachmentApiClient>(ATTACHMENT_KEY);
		using MemoryStream file = new("attachment-bytes"u8.ToArray());

		// Act
		using ApiResponse<ServiceNowAttachmentInfo> response = await client.UploadAttachmentAsync("incident", "abc", new StreamPart(file, "log.txt", "text/plain"), TestContext.Current.CancellationToken);

		// Assert
		Assert.True(response.IsSuccessStatusCode);
		Assert.Equal(2, handler.CallCount);
	}

	#endregion
}
