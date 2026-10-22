// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.ServiceNow.DTFx.Internal;

namespace GoldBull.ServiceNow.DTFx;

/// <summary>
/// Verifies what <see cref="IServiceNowImportApiActivities"/> reports and counts when an import set call fails: the real keyed Refit client runs over a stub
/// handler, only the network is replaced.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ServiceNowImportApiActivitiesTests
{
	private const string CLIENT_KEY = "ServiceNow";

	private const string CREDENTIAL = "c2VjcmV0LWNyZWRlbnRpYWw=";

	private const string RECORD_VALUE = "secret-record-value";

	private const string NULL_RESULT = """{"import_set":"ISET0001","staging_table":"u_staging","result":null}""";

	/// <summary>
	/// Verifies that a success status with a body that cannot be read reports why, without the request or its credentials, and counts one
	/// failure.
	/// </summary>
	/// <param name="operation">The operation to call.</param>
	[Theory]
	[InlineData("get_v2")]
	[InlineData("post_v2")]
	public async Task Operation_WhenTheResultIsNull_ReportsWhyAndCountsOneFailure(string operation)
	{
		// Arrange
		using StubServiceNowHandler handler = new(static _ => StubServiceNowHandler.Json(HttpStatusCode.OK, NULL_RESULT));
		using TestMeterFactory meters = new();
		await using ServiceProvider provider = BuildProvider(handler);

		// Act
		(ActivityCode code, string? error) = await RunAsync(Create(provider, meters), operation);

		// Assert
		Assert.Equal(ActivityCode.Failure, code);
		Assert.Contains("deserializing the response", error, StringComparison.Ordinal);
		Assert.Contains("\"result\": null", error, StringComparison.Ordinal);
		Assert.DoesNotContain("Status code", error, StringComparison.Ordinal);
		Assert.DoesNotContain(CREDENTIAL, error, StringComparison.Ordinal);
		Assert.DoesNotContain(RECORD_VALUE, error, StringComparison.Ordinal);
		Assert.Equal(1, meters.Total($"activity.servicenow_import_api.{operation}.failures"));
	}

	/// <summary>
	/// Verifies that a refused call reports its status, without the message of the server, and counts one failure.
	/// </summary>
	/// <param name="operation">The operation to call.</param>
	[Theory]
	[InlineData("get_v2")]
	[InlineData("post_v2")]
	public async Task Operation_WhenServiceNowRefuses_ReportsTheStatusAndCountsOneFailure(string operation)
	{
		// Arrange
		using StubServiceNowHandler handler = new(static _ => StubServiceNowHandler.Json(HttpStatusCode.BadRequest, """{"error":{"message":"secret-server-detail"},"status":"failure"}"""));
		using TestMeterFactory meters = new();
		await using ServiceProvider provider = BuildProvider(handler);

		// Act
		(ActivityCode code, string? error) = await RunAsync(Create(provider, meters), operation);

		// Assert
		Assert.Equal(ActivityCode.Failure, code);
		Assert.Contains("Status code: BadRequest", error, StringComparison.Ordinal);
		Assert.DoesNotContain("secret-server-detail", error, StringComparison.Ordinal);
		Assert.Equal(1, meters.Total($"activity.servicenow_import_api.{operation}.failures"));
	}

	private static ServiceProvider BuildProvider(StubServiceNowHandler handler)
	{
		ServiceCollection services = new();
		services.AddHttpClient(CLIENT_KEY, static client =>
				{
					client.BaseAddress = new Uri("https://example.service-now.com");
					client.DefaultRequestHeaders.Authorization = new("Basic", CREDENTIAL);
				})
				.ConfigurePrimaryHttpMessageHandler(() => handler);
		services.AddServiceNowImportApiClient(CLIENT_KEY);

		return services.BuildServiceProvider();
	}

	private static ServiceNowImportApiActivities Create(ServiceProvider provider, TestMeterFactory meters)
		=> new(provider.GetRequiredKeyedService<IServiceNowImportApiClient>(CLIENT_KEY), logger: null, meters);

	private static async Task<(ActivityCode Code, string? Error)> RunAsync(ServiceNowImportApiActivities activities, string operation)
	{
		ActivityResponse<ServiceNowImportSetResponse> response = operation == "get_v2"
			? await activities.GetV2Async("u_staging", "abc123")
			: await activities.PostV2Async("u_staging", new Dictionary<string, object> { ["u_value"] = RECORD_VALUE });

		return (response.Code, response.Error);
	}
}
