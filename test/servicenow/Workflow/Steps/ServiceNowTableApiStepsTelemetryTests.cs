// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Reflection;

using GoldBull.ServiceNow.Workflow.Internal;

namespace GoldBull.ServiceNow.Workflow.Steps;

/// <summary>
/// Verifies that the steps of <see cref="IServiceNowTableApiSteps"/> dispose the responses they read and count every failure they report:
/// the real keyed Refit client runs over a stub handler, only the network is replaced.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ServiceNowTableApiStepsTelemetryTests
{
	private const string CLIENT_KEY = "ServiceNow";

	private const string ENVELOPE = """{"result":{"sys_id":"abc123","number":"INC0000001"}}""";

	private const string REFUSAL = """{"error":{"message":"bad"},"status":"failure"}""";

	/// <summary>
	/// Verifies that every operation leaves its failure counter alone when ServiceNow accepts the call.
	/// </summary>
	/// <param name="operation">The operation to call.</param>
	[Theory]
	[InlineData("delete_record_v1")]
	[InlineData("create_record_v2")]
	[InlineData("get_record_by_id_v2")]
	[InlineData("update_record_v2")]
	[InlineData("replace_record_v2")]
	public async Task Operation_WhenServiceNowAccepts_CountsNoFailure(string operation)
	{
		// Arrange
		using HttpResponseMessage answer = StubServiceNowHandler.Json(HttpStatusCode.OK, ENVELOPE);
		using StubServiceNowHandler handler = new(_ => answer);
		using TestMeterFactory meters = new();
		await using ServiceProvider provider = BuildProvider(handler);

		// Act
		StepCode code = await RunAsync(CreateSteps(provider, meters), operation);

		// Assert
		Assert.Equal(StepCode.Success, code);
		Assert.Equal(0, meters.Total($"step.servicenow_table_api.{operation}.failures"));
	}

	/// <summary>
	/// Verifies that every operation reports a refused call as a failure and counts it once.
	/// </summary>
	/// <param name="operation">The operation to call.</param>
	[Theory]
	[InlineData("delete_record_v1")]
	[InlineData("create_record_v2")]
	[InlineData("get_record_by_id_v2")]
	[InlineData("update_record_v2")]
	[InlineData("replace_record_v2")]
	public async Task Operation_WhenServiceNowRefuses_CountsOneFailure(string operation)
	{
		// Arrange
		using HttpResponseMessage answer = StubServiceNowHandler.Json(HttpStatusCode.BadRequest, REFUSAL);
		using StubServiceNowHandler handler = new(_ => answer);
		using TestMeterFactory meters = new();
		await using ServiceProvider provider = BuildProvider(handler);

		// Act
		StepCode code = await RunAsync(CreateSteps(provider, meters), operation);

		// Assert
		Assert.Equal(StepCode.Failure, code);
		Assert.Equal(1, meters.Total($"step.servicenow_table_api.{operation}.failures"));
	}

	/// <summary>
	/// Verifies that a refused list query reports a failure and counts it once.
	/// </summary>
	[Fact]
	public async Task GetV2Async_ForAListThatIsRefused_CountsOneFailure()
	{
		// Arrange
		using StubServiceNowHandler handler = new(static _ => StubServiceNowHandler.Json(HttpStatusCode.BadRequest, REFUSAL));
		using TestMeterFactory meters = new();
		await using ServiceProvider provider = BuildProvider(handler);

		// Act
		StepResponse<IEnumerable<Dictionary<string, string>>> response = await CreateSteps(provider, meters).GetV2Async<Dictionary<string, string>>(
			"incident", new ServiceNowParmsExtended(), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(StepCode.Failure, response.Code);
		Assert.Equal(1, meters.Total("step.servicenow_table_api.get_records_v2.failures"));
	}

	/// <summary>
	/// Verifies that every operation that holds an <see cref="ApiResponse{T}"/> disposes it, whether ServiceNow accepted the call or not.
	/// </summary>
	/// <param name="operation">The operation to call.</param>
	/// <param name="status">The status of the response.</param>
	/// <remarks>
	/// A stand-in client hands the response to the step: behind the real client Refit has disposed the HTTP response already, which would hide a
	/// response that nobody disposes.
	/// </remarks>
	[Theory]
	[InlineData("delete_record_v1", HttpStatusCode.OK)]
	[InlineData("delete_record_v1", HttpStatusCode.BadRequest)]
	[InlineData("create_record_v2", HttpStatusCode.OK)]
	[InlineData("create_record_v2", HttpStatusCode.BadRequest)]
	[InlineData("get_record_by_id_v2", HttpStatusCode.OK)]
	[InlineData("get_record_by_id_v2", HttpStatusCode.BadRequest)]
	[InlineData("update_record_v2", HttpStatusCode.OK)]
	[InlineData("update_record_v2", HttpStatusCode.BadRequest)]
	[InlineData("replace_record_v2", HttpStatusCode.OK)]
	[InlineData("replace_record_v2", HttpStatusCode.BadRequest)]
	public async Task Operation_DisposesTheResponseItReads(string operation, HttpStatusCode status)
	{
		// Arrange
		using TrackingResponse answer = new(status);
		IServiceNowTableApiClient client = DispatchProxy.Create<IServiceNowTableApiClient, OneResponseClient>();
		((OneResponseClient)client).Response = answer;

		// Act
		await RunAsync(new ServiceNowTableApiSteps(client, logger: null, meterFactory: null), operation);

		// Assert
		Assert.True(answer.IsDisposed);
	}

	private static ServiceProvider BuildProvider(StubServiceNowHandler handler)
	{
		ServiceCollection services = new();
		services.AddHttpClient(CLIENT_KEY, client => client.BaseAddress = new Uri("https://example.service-now.com"))
				.ConfigurePrimaryHttpMessageHandler(() => handler);
		services.AddServiceNowTableApiClient(CLIENT_KEY);
		return services.BuildServiceProvider();
	}

	private static ServiceNowTableApiSteps CreateSteps(ServiceProvider provider, TestMeterFactory meters)
		=> new(provider.GetRequiredKeyedService<IServiceNowTableApiClient>(CLIENT_KEY), logger: null, meters);

	private static async Task<StepCode> RunAsync(ServiceNowTableApiSteps steps, string operation)
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		Dictionary<string, string> change = new() { ["short_description"] = "changed" };
		return operation switch
		{
			"delete_record_v1" => (await steps.DeleteRecordV1Async("incident", "abc123")).Code,
			"create_record_v2" => (await steps.CreateV2Async<Dictionary<string, string>, Dictionary<string, string>>("incident", change, cancellationToken: cancellationToken)).Code,
			"get_record_by_id_v2" => (await steps.GetV2Async<Dictionary<string, string>>("incident", "abc123", cancellationToken: cancellationToken)).Code,
			"update_record_v2" => (await steps.UpdateV2Async<Dictionary<string, string>, Dictionary<string, string>>("incident", "abc123", change, cancellationToken: cancellationToken)).Code,
			"replace_record_v2" => (await steps.ReplaceV2Async<Dictionary<string, string>, Dictionary<string, string>>("incident", "abc123", change, cancellationToken: cancellationToken)).Code,
			_ => throw new ArgumentOutOfRangeException(nameof(operation), operation, "Unknown operation."),
		};
	}

	/// <summary>A response that records whether it was disposed.</summary>
	private sealed class TrackingResponse : HttpResponseMessage
	{
		public TrackingResponse(HttpStatusCode statusCode)
			: base(statusCode)
		{
			// Refit refuses to wrap a response that has no request.
			RequestMessage = new HttpRequestMessage(HttpMethod.Get, "https://example.service-now.com");
		}

		public bool IsDisposed { get; private set; }

		protected override void Dispose(bool disposing)
		{
			IsDisposed = true;
			base.Dispose(disposing);
		}
	}

	/// <summary>A Table API client that answers every call of the operations with the same response.</summary>
	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "DispatchProxy.Create instantiates it.")]
	[SuppressMessage("Performance", "CA1852:Seal internal types", Justification = "DispatchProxy derives from the type, so it cannot be sealed.")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The code under test disposes the response it is given.")]
	private class OneResponseClient : DispatchProxy
	{
		public HttpResponseMessage? Response { get; set; }

		protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
			=> targetMethod?.ReturnType == typeof(Task<ApiResponse<ServiceNowTableRecordResult>>)
				? Task.FromResult(new ApiResponse<ServiceNowTableRecordResult>(Response!, null, new RefitSettings()))
				: Task.FromResult(new ApiResponse<Dictionary<string, string>>(Response!, [], new RefitSettings()));
	}
}
