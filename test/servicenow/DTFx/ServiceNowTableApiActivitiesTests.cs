// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Reflection;

using GoldBull.ServiceNow.DTFx.Internal;

using Refit;

namespace GoldBull.ServiceNow.DTFx;

/// <summary>
/// Verifies the generic (V2) ServiceNow Table API activities end to end against a stubbed ServiceNow: the real Refit Table API client and the
/// real response transformer run, only the network is replaced. These activities read the content of the <c>result</c> member, so they depend on
/// the transformer unwrapping the envelope.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ServiceNowTableApiActivitiesTests
{
	private const string ONE_RECORD = """{"sys_id":"abc123","number":"INC0000001","short_description":"first"}""";

	/// <summary>A request body for the create, update and replace activities.</summary>
	/// <param name="ShortDescription">The short description.</param>
	internal sealed record IncidentChange([property: JsonPropertyName("short_description")] string ShortDescription);

	/// <summary>
	/// Verifies that the list query returns the records of the <c>result</c> array.
	/// </summary>
	[Fact]
	public async Task GetV2Async_ForAList_ReturnsTheRecords()
	{
		// Arrange
		await using ServiceNowTableApiActivitiesHost host = ServiceNowTableApiActivitiesHost.Create(static _ => StubServiceNowHandler.Json(HttpStatusCode.OK, $$"""{"result":[{{ONE_RECORD}},{"sys_id":"def456","number":"INC0000002","short_description":"second"}]}"""));

		// Act
		ActivityResponse<IEnumerable<Dictionary<string, string>>> response = await host.Activities.GetV2Async<Dictionary<string, string>>(
			"incident", new ServiceNowParmsExtended { QueryString = "active=true", Limit = 2 }, cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ActivityCode.Success, response.Code);
		Assert.Equal(["INC0000001", "INC0000002"], response.Data!.Select(static r => r["number"]));
		Assert.Equal("active=true^ORDERBYsys_created_on^ORDERBYnumber", Assert.Single(host.Handler.Requests).Parameter("sysparm_query"));
	}

	/// <summary>
	/// Verifies that the read by <c>sys_id</c> returns the record of the <c>result</c> object, and a 404 is reported as not found.
	/// </summary>
	[Fact]
	public async Task GetV2Async_ForOneRecord_ReturnsTheRecordOrNotFound()
	{
		// Arrange
		await using ServiceNowTableApiActivitiesHost host = ServiceNowTableApiActivitiesHost.Create(static request => request.Uri.AbsolutePath.EndsWith("/abc123", StringComparison.Ordinal)
			? StubServiceNowHandler.Envelope(ONE_RECORD)
			: StubServiceNowHandler.Json(HttpStatusCode.NotFound, """{"error":{"message":"No Record found"},"status":"failure"}"""));

		// Act
		ActivityResponse<Dictionary<string, string>> found = await host.Activities.GetV2Async<Dictionary<string, string>>("incident", "abc123", cancellationToken: TestContext.Current.CancellationToken);
		ActivityResponse<Dictionary<string, string>> missing = await host.Activities.GetV2Async<Dictionary<string, string>>("incident", "zzz", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ActivityCode.Success, found.Code);
		Assert.Equal("INC0000001", found.Data!["number"]);
		Assert.Equal(ActivityCode.NotFound, missing.Code);
	}

	/// <summary>
	/// Verifies that the create activity sends the record and returns the created record of the <c>result</c> object.
	/// </summary>
	[Fact]
	public async Task CreateV2Async_SendsTheRecordAndReturnsTheCreatedRecord()
	{
		// Arrange
		await using ServiceNowTableApiActivitiesHost host = ServiceNowTableApiActivitiesHost.Create(static _ => StubServiceNowHandler.Json(HttpStatusCode.Created, $$"""{"result":{{ONE_RECORD}}}"""));

		// Act
		ActivityResponse<Dictionary<string, string>> response = await host.Activities.CreateV2Async<IncidentChange, Dictionary<string, string>>(
			"incident", new IncidentChange("first"), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ActivityCode.Success, response.Code);
		Assert.Equal("abc123", response.Data!["sys_id"]);
		RecordedRequest call = Assert.Single(host.Handler.Requests);
		Assert.Equal(HttpMethod.Post, call.Method);
		Assert.Equal("""{"short_description":"first"}""", call.Body);
	}

	/// <summary>
	/// Verifies that the update activity sends a PATCH and returns the updated record of the <c>result</c> object.
	/// </summary>
	[Fact]
	public async Task UpdateV2Async_SendsAPatchAndReturnsTheUpdatedRecord()
	{
		// Arrange
		await using ServiceNowTableApiActivitiesHost host = ServiceNowTableApiActivitiesHost.Create(static _ => StubServiceNowHandler.Envelope(ONE_RECORD));

		// Act
		ActivityResponse<Dictionary<string, string>> response = await host.Activities.UpdateV2Async<IncidentChange, Dictionary<string, string>>(
			"incident", "abc123", new IncidentChange("changed"), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ActivityCode.Success, response.Code);
		Assert.Equal("INC0000001", response.Data!["number"]);
		RecordedRequest call = Assert.Single(host.Handler.Requests);
		Assert.Equal(HttpMethod.Patch, call.Method);
		Assert.Equal("/api/now/table/incident/abc123", call.Uri.AbsolutePath);
		Assert.Equal("""{"short_description":"changed"}""", call.Body);
	}

	/// <summary>
	/// Verifies that the replace activity sends a PUT and returns the replaced record of the <c>result</c> object.
	/// </summary>
	[Fact]
	public async Task ReplaceV2Async_SendsAPutAndReturnsTheReplacedRecord()
	{
		// Arrange
		await using ServiceNowTableApiActivitiesHost host = ServiceNowTableApiActivitiesHost.Create(static _ => StubServiceNowHandler.Envelope(ONE_RECORD));

		// Act
		ActivityResponse<Dictionary<string, string>> response = await host.Activities.ReplaceV2Async<IncidentChange, Dictionary<string, string>>(
			"incident", "abc123", new IncidentChange("replaced"), apiVersion: "v2", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ActivityCode.Success, response.Code);
		Assert.Equal("abc123", response.Data!["sys_id"]);
		RecordedRequest call = Assert.Single(host.Handler.Requests);
		Assert.Equal(HttpMethod.Put, call.Method);
		Assert.Equal("/api/now/v2/table/incident/abc123", call.Uri.AbsolutePath);
	}

	/// <summary>
	/// Verifies that a server error is reported as a failure result and not as a thrown exception, and that the server's message is not echoed.
	/// </summary>
	[Fact]
	public async Task CreateV2Async_WhenTheServerFails_ReturnsAFailureWithoutTheServerMessage()
	{
		// Arrange
		await using ServiceNowTableApiActivitiesHost host = ServiceNowTableApiActivitiesHost.Create(static _ => StubServiceNowHandler.Json(HttpStatusCode.InternalServerError, """{"error":{"message":"secret-server-detail"},"status":"failure"}"""));

		// Act
		ActivityResponse<Dictionary<string, string>> response = await host.Activities.CreateV2Async<IncidentChange, Dictionary<string, string>>(
			"incident", new IncidentChange("first"), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ActivityCode.Failure, response.Code);
		Assert.Contains("InternalServerError", response.Error, StringComparison.Ordinal);
		Assert.DoesNotContain("secret-server-detail", response.Error, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a transport failure (refused connection, timeout) is reported as a failure result: Refit returns it as the error of the response and the activity maps it.
	/// </summary>
	[Fact]
	public async Task GetV2Async_WhenTheTransportFails_ReturnsAFailureResult()
	{
		// Arrange
		await using ServiceNowTableApiActivitiesHost host = ServiceNowTableApiActivitiesHost.Create(static _ => throw new HttpRequestException("connection refused"));

		// Act
		ActivityResponse<Dictionary<string, string>> response = await host.Activities.GetV2Async<Dictionary<string, string>>("incident", "abc123", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ActivityCode.Failure, response.Code);
		Assert.StartsWith("Failed to get record abc123 from incident.", response.Error, StringComparison.Ordinal);
	}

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
		using HttpResponseMessage answer = StubServiceNowHandler.Json(HttpStatusCode.OK, $$"""{"result":{{ONE_RECORD}}}""");
		await using ServiceNowTableApiActivitiesHost host = ServiceNowTableApiActivitiesHost.Create(_ => answer);

		// Act
		ActivityCode code = await RunAsync(host.Activities, operation);

		// Assert
		Assert.Equal(ActivityCode.Success, code);
		Assert.Equal(0, host.Meters.Total($"activity.servicenow_table_api.{operation}.failures"));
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
		using HttpResponseMessage answer = StubServiceNowHandler.Json(HttpStatusCode.BadRequest, """{"error":{"message":"bad"},"status":"failure"}""");
		await using ServiceNowTableApiActivitiesHost host = ServiceNowTableApiActivitiesHost.Create(_ => answer);

		// Act
		ActivityCode code = await RunAsync(host.Activities, operation);

		// Assert
		Assert.Equal(ActivityCode.Failure, code);
		Assert.Equal(1, host.Meters.Total($"activity.servicenow_table_api.{operation}.failures"));
	}

	/// <summary>
	/// Verifies that a refused list query reports a failure and counts it once.
	/// </summary>
	[Fact]
	public async Task GetV2Async_ForAListThatIsRefused_CountsOneFailure()
	{
		// Arrange
		await using ServiceNowTableApiActivitiesHost host = ServiceNowTableApiActivitiesHost.Create(static _ => StubServiceNowHandler.Json(HttpStatusCode.BadRequest, """{"error":{"message":"bad"},"status":"failure"}"""));

		// Act
		ActivityResponse<IEnumerable<Dictionary<string, string>>> response = await host.Activities.GetV2Async<Dictionary<string, string>>(
			"incident", new ServiceNowParmsExtended(), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ActivityCode.Failure, response.Code);
		Assert.Equal(1, host.Meters.Total("activity.servicenow_table_api.get_records_v2.failures"));
	}

	/// <summary>
	/// Verifies that every operation that holds an <see cref="ApiResponse{T}"/> disposes it, whether ServiceNow accepted the call or not.
	/// </summary>
	/// <param name="operation">The operation to call.</param>
	/// <param name="status">The status of the response.</param>
	/// <remarks>
	/// A stand-in client hands the response to the activity: behind the real client Refit has disposed the HTTP response already, which would hide a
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
		await RunAsync(new ServiceNowTableApiActivities(client, logger: null, meterFactory: null), operation);

		// Assert
		Assert.True(answer.IsDisposed);
	}

	private static async Task<ActivityCode> RunAsync(ServiceNowTableApiActivities activities, string operation)
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		IncidentChange change = new("changed");
		return operation switch
		{
			"delete_record_v1" => (await activities.DeleteRecordV1Async("incident", "abc123")).Code,
			"create_record_v2" => (await activities.CreateV2Async<IncidentChange, Dictionary<string, string>>("incident", change, cancellationToken: cancellationToken)).Code,
			"get_record_by_id_v2" => (await activities.GetV2Async<Dictionary<string, string>>("incident", "abc123", cancellationToken: cancellationToken)).Code,
			"update_record_v2" => (await activities.UpdateV2Async<IncidentChange, Dictionary<string, string>>("incident", "abc123", change, cancellationToken: cancellationToken)).Code,
			"replace_record_v2" => (await activities.ReplaceV2Async<IncidentChange, Dictionary<string, string>>("incident", "abc123", change, cancellationToken: cancellationToken)).Code,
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
