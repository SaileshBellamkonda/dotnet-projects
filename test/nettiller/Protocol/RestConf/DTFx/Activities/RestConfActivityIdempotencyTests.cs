// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.RestConf.DTFx.Activities;

/// <summary>
/// Tests of what happens when the engine delivers an activity again: each activity is run twice against a device that keeps its data and answers the way RFC 8040 says, and the state of the device and the outcome of the second run are compared with what the interface
/// of the activities promises.
/// </summary>
/// <remarks>
/// <para>
/// The promise, by activity: a read, a PUT and a merge PATCH leave the device in the same state however often they run, a DELETE does too and its second run is a success only when the request ignores a missing resource, and a POST is not safe to deliver again: the second
/// run is refused by the device with a conflict and the activity fails. An activity never reads first to hide the difference, never retries by itself and never sends more than one request that changes the device.
/// </para>
/// </remarks>
public sealed class RestConfActivityIdempotencyTests
{
	private const string PATH = "ietf-interfaces:interfaces/interface=eth0";

	private const string BODY = """{"ietf-interfaces:interface":[{"name":"eth0","enabled":true}]}""";

	/// <summary>Gets what a write that was answered with a failure status reaches the activities as, from the table that the workflow twin reads too.</summary>
	/// <value>The verb, the status of the answer, the code that the activity reports, whether a retry policy that reads the code must not repeat it, and whether the failure carries the rollback token.</value>
	public static TheoryData<string, string, string, bool, bool> WriteFailures => RestConfParityCases.WriteFailures;

	private static Task WriteAsync(IRestConfActivities activities, string verb) => verb switch
	{
		"Put" => activities.PutAsync(new RestConfPutActivityRequestV1("ietf-interfaces:interfaces", "{}")).WaitAsync(TestContext.Current.CancellationToken),
		"Patch" => activities.PatchAsync(new RestConfPatchActivityRequestV1("ietf-interfaces:interfaces", "{}")).WaitAsync(TestContext.Current.CancellationToken),
		"Post" => activities.PostAsync(new RestConfPostActivityRequestV1("ietf-interfaces:interfaces", "{}")).WaitAsync(TestContext.Current.CancellationToken),
		_ => activities.DeleteAsync(new RestConfDeleteActivityRequestV1("ietf-interfaces:interfaces")).WaitAsync(TestContext.Current.CancellationToken),
	};

	private static (FakeRestConfDevice Device, FakeRestConfClient Client) Served()
	{
		FakeRestConfDevice device = new();
		return (device, device.Serve(new FakeRestConfClient()));
	}

	/// <summary>
	/// Verifies that delivering a PUT again leaves the device with the same data: the first run creates the resource, the second replaces it with the same data, and each run sends one request and no read.
	/// </summary>
	[Fact(Timeout = 30_000)]
	public async Task PutAsync_RunTwice_LeavesTheDeviceInTheSameState()
	{
		// Arrange
		(FakeRestConfDevice device, FakeRestConfClient client) = Served();
		await using ServiceProvider provider = RestConfActivityHost.Build(client);
		IRestConfActivities activities = RestConfActivityHost.Activities(provider);

		// Act
		RestConfPutActivityResultV1 first = await activities.PutAsync(new RestConfPutActivityRequestV1(PATH, BODY)).WaitAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);
		IReadOnlyDictionary<string, string> afterFirst = device.Data;
		RestConfPutActivityResultV1 second = await activities.PutAsync(new RestConfPutActivityRequestV1(PATH, BODY)).WaitAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal((201, true), (first.StatusCode, first.Executed));
		Assert.Equal((204, true), (second.StatusCode, second.Executed));
		Assert.Equal(afterFirst, device.Data);
		Assert.Equal([FakeRestConfClient.PUT, FakeRestConfClient.PUT], [.. client.Calls.Select(static call => call.Verb)]);
	}

	/// <summary>
	/// Verifies that delivering a PATCH again leaves the device with the same data, and sends one request each time.
	/// </summary>
	[Fact(Timeout = 30_000)]
	public async Task PatchAsync_RunTwice_LeavesTheDeviceInTheSameState()
	{
		// Arrange
		(FakeRestConfDevice device, FakeRestConfClient client) = Served();
		device.Seed(PATH, """{"ietf-interfaces:interface":[{"name":"eth0","enabled":false}]}""");
		await using ServiceProvider provider = RestConfActivityHost.Build(client);
		IRestConfActivities activities = RestConfActivityHost.Activities(provider);

		// Act
		RestConfPatchActivityResultV1 first = await activities.PatchAsync(new RestConfPatchActivityRequestV1(PATH, BODY)).WaitAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);
		IReadOnlyDictionary<string, string> afterFirst = device.Data;
		RestConfPatchActivityResultV1 second = await activities.PatchAsync(new RestConfPatchActivityRequestV1(PATH, BODY)).WaitAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.True(first.Executed && second.Executed);
		Assert.Equal(afterFirst, device.Data);
		Assert.Equal(BODY, device.Data[PATH]);
		Assert.Equal([FakeRestConfClient.PATCH, FakeRestConfClient.PATCH], [.. client.Calls.Select(static call => call.Verb)]);
	}

	/// <summary>
	/// Verifies that delivering a read again changes nothing and returns the same answer, for the data and for the capabilities.
	/// </summary>
	[Fact(Timeout = 30_000)]
	public async Task Reads_RunTwice_ChangeNothingAndAnswerTheSame()
	{
		// Arrange
		(FakeRestConfDevice device, FakeRestConfClient client) = Served();
		device.Seed(PATH, BODY);
		IReadOnlyDictionary<string, string> before = device.Data;
		await using ServiceProvider provider = RestConfActivityHost.Build(client);
		IRestConfActivities activities = RestConfActivityHost.Activities(provider);

		// Act
		RestConfGetActivityResultV1 first = await activities.GetAsync(new RestConfGetActivityRequestV1(PATH)).WaitAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);
		RestConfGetActivityResultV1 second = await activities.GetAsync(new RestConfGetActivityRequestV1(PATH)).WaitAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);
		RestConfGetCapabilitiesActivityResultV1 capabilities = await activities.GetCapabilitiesAsync(new RestConfGetCapabilitiesActivityRequestV1()).WaitAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);
		RestConfGetCapabilitiesActivityResultV1 again = await activities.GetCapabilitiesAsync(new RestConfGetCapabilitiesActivityRequestV1()).WaitAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal((first.StatusCode, first.Found, first.Body, first.Encoding, first.ETag), (second.StatusCode, second.Found, second.Body, second.Encoding, second.ETag));
		Assert.Equal(BODY, first.Body);
		Assert.Equal(before, device.Data);
		Assert.Equal(capabilities.Modules, again.Modules);
	}

	/// <summary>
	/// Verifies that delivering a DELETE again leaves the device with the same data: the first run deletes the resource, and the second run, which finds it gone, is a success when the request ignores a missing resource, and is a failure of the device's refusal when it does not;
	/// either way the device holds nothing of the resource afterwards.
	/// </summary>
	[Fact(Timeout = 30_000)]
	public async Task DeleteAsync_RunTwice_IsASuccessOnlyWithIgnoreMissing()
	{
		// Arrange
		(FakeRestConfDevice device, FakeRestConfClient client) = Served();
		device.Seed(PATH, BODY);
		await using ServiceProvider provider = RestConfActivityHost.Build(client);
		IRestConfActivities activities = RestConfActivityHost.Activities(provider);

		// Act
		RestConfDeleteActivityResultV1 first = await activities.DeleteAsync(new RestConfDeleteActivityRequestV1(PATH) { IgnoreMissing = true }).WaitAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);
		RestConfDeleteActivityResultV1 ignored = await activities.DeleteAsync(new RestConfDeleteActivityRequestV1(PATH) { IgnoreMissing = true }).WaitAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);
		(_, string code) = await RestConfActivityHost.FailureOfAsync(() => activities.DeleteAsync(new RestConfDeleteActivityRequestV1(PATH)).WaitAsync(TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.Equal((204, true, false), (first.StatusCode, first.Executed, first.AlreadyMissing));
		Assert.Equal((404, false, true), (ignored.StatusCode, ignored.Executed, ignored.AlreadyMissing));
		Assert.Equal("ConfigRejected", code);
		Assert.Empty(device.Data);
	}

	/// <summary>
	/// Verifies that a DELETE with <c>IgnoreMissing</c> does not hide a resource that is still there: the device refuses the delete for another reason, the read finds the resource, and the activity fails with the code of the refusal and leaves the resource alone.
	/// </summary>
	[Fact(Timeout = 30_000)]
	public async Task DeleteAsync_WithIgnoreMissing_WhenTheDeviceRefusesForAnotherReason_StillFailsAndKeepsTheResource()
	{
		// Arrange
		(FakeRestConfDevice device, FakeRestConfClient client) = Served();
		device.Seed(PATH, BODY);
		Func<FakeRestConfClient.Call, CancellationToken, Task<RestConfResponse>> served = client.Handler;
		client.Handler = (call, token) => call.Verb == FakeRestConfClient.DELETE
			? Task.FromException<RestConfResponse>(new DeviceConfigException("The device answered the delete with status 409.") { DeviceStateImpact = DeviceStateImpact.None })
			: served(call, token);
		await using ServiceProvider provider = RestConfActivityHost.Build(client);

		// Act
		(_, string code) = await RestConfActivityHost.FailureOfAsync(() => RestConfActivityHost.Activities(provider).DeleteAsync(new RestConfDeleteActivityRequestV1(PATH) { IgnoreMissing = true }).WaitAsync(TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.Equal("ConfigRejected", code);
		Assert.Equal(BODY, device.Data[PATH]);
	}

	/// <summary>
	/// Verifies that a POST is not safe to deliver again: the first run creates the child, and the second run is refused by the device with a conflict and fails as <c>ConfigRejected</c>, which a retry policy does not repeat; the device holds one child and the activity did not
	/// read first to make the second run look like a success.
	/// </summary>
	[Fact(Timeout = 30_000)]
	public async Task PostAsync_RunTwice_FailsTheSecondTimeAndLeavesOneChild()
	{
		// Arrange
		(FakeRestConfDevice device, FakeRestConfClient client) = Served();
		await using ServiceProvider provider = RestConfActivityHost.Build(client);
		IRestConfActivities activities = RestConfActivityHost.Activities(provider);
		RestConfPostActivityRequestV1 request = new("ietf-interfaces:interfaces", "eth0");

		// Act
		RestConfPostActivityResultV1 first = await activities.PostAsync(request).WaitAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);
		(DurableTaskFailureException failure, string code) = await RestConfActivityHost.FailureOfAsync(() => activities.PostAsync(request).WaitAsync(TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.Equal((201, true, "ietf-interfaces:interfaces/eth0"), (first.StatusCode, first.Executed, first.Location));
		Assert.Equal("ConfigRejected", code);
		Assert.True(NetTillerFailure.IsNonRetriable(failure));
		Assert.Single(device.Data);
		Assert.Equal([FakeRestConfClient.POST, FakeRestConfClient.POST], [.. client.Calls.Select(static call => call.Verb)]);
	}

	/// <summary>
	/// Verifies that a POST whose answer was lost is not delivered again blindly: a server error after the request was sent (500, or 503 which the client raises as a busy device) is reported as <c>UnknownAfterChange</c>, which is not retriable, so the orchestration has
	/// to look at the device (with a read) before it decides.
	/// </summary>
	/// <param name="status">The answer of the device, as <see cref="AfterWrite"/> shapes it.</param>
	[Theory(Timeout = 30_000)]
	[InlineData("500")]
	[InlineData("503")]
	public async Task PostAsync_AfterAServerError_IsNotRetriableAndTheDeviceMayHoldTheChild(string status)
	{
		// Arrange
		(FakeRestConfDevice device, FakeRestConfClient client) = Served();
		Func<FakeRestConfClient.Call, CancellationToken, Task<RestConfResponse>> served = client.Handler;
		client.Handler = async (call, token) =>
		{
			RestConfResponse answer = await served(call, token).ConfigureAwait(false);
			return call.Verb == FakeRestConfClient.POST
				? throw RestConfParityCases.AfterWrite(status)
				: answer;
		};
		await using ServiceProvider provider = RestConfActivityHost.Build(client);
		IRestConfActivities activities = RestConfActivityHost.Activities(provider);

		// Act
		(DurableTaskFailureException failure, string code) = await RestConfActivityHost.FailureOfAsync(() => activities.PostAsync(new RestConfPostActivityRequestV1("ietf-interfaces:interfaces", "eth0")).WaitAsync(TestContext.Current.CancellationToken)).ConfigureAwait(true);
		RestConfGetActivityResultV1 look = await activities.GetAsync(new RestConfGetActivityRequestV1("ietf-interfaces:interfaces/eth0")).WaitAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal("UnknownAfterChange", code);
		Assert.True(NetTillerFailure.IsNonRetriable(failure));
		Assert.Single(device.Data);
		Assert.True(look.Found);
	}

	/// <summary>
	/// Verifies, with the exceptions that the real client raises for a write that was answered with a failure status, what a retry policy that reads the code of the failure sees: a POST or a PATCH that the device may have applied is never reported with a code that
	/// a retry policy repeats (<c>UnknownAfterChange</c>, or the non-retriable code that the failure already had), a refusal that proves that nothing ran keeps its code and is not marked, and a PUT or a DELETE, which a repeat leaves in the same state, keep the code that
	/// a retry policy repeats.
	/// </summary>
	/// <param name="verb">The write activity.</param>
	/// <param name="status">The answer of the device, as <see cref="AfterWrite"/> shapes it.</param>
	/// <param name="expectedCode">The code of the reason.</param>
	/// <param name="notRetriable">Whether a retry policy that reads the code must not repeat the activity.</param>
	/// <param name="token">Whether the reason carries the token that says that the device may have changed.</param>
	[Theory(Timeout = 30_000)]
	[MemberData(nameof(WriteFailures))]
	public async Task WriteActivities_ReportAFailureAfterTheWrite_WithACodeThatSaysWhetherARepeatIsSafe(string verb, string status, string expectedCode, bool notRetriable, bool token)
	{
		// Arrange
		FakeRestConfClient client = new FakeRestConfClient().Throws(RestConfParityCases.AfterWrite(status));
		await using ServiceProvider provider = RestConfActivityHost.Build(client);

		// Act
		(DurableTaskFailureException failure, string code) = await RestConfActivityHost.FailureOfAsync(() => WriteAsync(RestConfActivityHost.Activities(provider), verb).WaitAsync(TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.Equal(expectedCode, code);
		Assert.Equal(notRetriable, NetTillerFailure.IsNonRetriable(failure));
		Assert.Equal(token ? NetTillerRollbackOutcome.Unknown : NetTillerRollbackOutcome.NotNeeded, NetTillerFailure.GetRollbackOutcome(failure));
		Assert.Null(failure.InnerException);
		Assert.Single(client.Calls);
	}

	/// <summary>
	/// Verifies that no activity sends more than one request that changes the device in one run, and that a write is never followed by a read except the one that <c>IgnoreMissing</c> asks for after a refusal: the activities do not retry by themselves.
	/// </summary>
	[Fact(Timeout = 30_000)]
	public async Task WriteActivities_SendOneRequestEach_AndRetryNothing()
	{
		// Arrange
		FakeRestConfClient client = new FakeRestConfClient().Throws(RestConfParityCases.AfterWrite("503"));
		await using ServiceProvider provider = RestConfActivityHost.Build(client);
		IRestConfActivities activities = RestConfActivityHost.Activities(provider);

		// Act
		string[] codes = new string[4];
		string[] verbs = ["Put", "Patch", "Post", "Delete"];
		for (int index = 0; index < verbs.Length; index++)
		{
			(_, codes[index]) = await RestConfActivityHost.FailureOfAsync(() => WriteAsync(activities, verbs[index]).WaitAsync(TestContext.Current.CancellationToken)).ConfigureAwait(true);
		}

		// Assert
		Assert.Equal([FakeRestConfClient.PUT, FakeRestConfClient.PATCH, FakeRestConfClient.POST, FakeRestConfClient.DELETE], [.. client.Calls.Select(static call => call.Verb)]);
		Assert.Equal(["DeviceBusy", "UnknownAfterChange", "UnknownAfterChange", "DeviceBusy"], codes);
	}
}
