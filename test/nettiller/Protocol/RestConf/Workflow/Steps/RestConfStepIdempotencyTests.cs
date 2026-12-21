// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.RestConf.Workflow.Steps;

/// <summary>
/// Tests of what happens when the engine delivers a step again: each step is run twice against a device that keeps its data and answers the way RFC 8040 says, and the state of the device and the outcome of the second run are compared with what the interface
/// of the steps promises.
/// </summary>
/// <remarks>
/// <para>
/// The promise, by step: a read, a PUT and a merge PATCH leave the device in the same state however often they run, a DELETE does too and its second run is a success only when the request ignores a missing resource, and a POST is not safe to deliver again: the second
/// run is refused by the device with a conflict and the step fails. A step never reads first to hide the difference, never retries by itself and never sends more than one request that changes the device.
/// </para>
/// </remarks>
public sealed class RestConfStepIdempotencyTests
{
	private const string PATH = "ietf-interfaces:interfaces/interface=eth0";

	private const string BODY = """{"ietf-interfaces:interface":[{"name":"eth0","enabled":true}]}""";

	/// <summary>Gets what a write that was answered with a failure status reaches the steps as, for every step that sends a write.</summary>
	/// <value>The step, the status of the answer, the code that the step reports, whether a retry policy that reads the code must not repeat it, and whether the failure carries the rollback token.</value>
	public static TheoryData<string, string, string, bool, bool> WriteFailures { get; } = new()
	{
		// A POST and a PATCH that the device may have applied are not repeated, whatever status said so.
		{ "Post", "503", "UnknownAfterChange", true, true },
		{ "Post", "500", "UnknownAfterChange", true, true },
		{ "Post", "302", "UnknownAfterChange", true, true },
		{ "Post", "501", "UnknownAfterChange", true, true },
		{ "Patch", "503", "UnknownAfterChange", true, true },
		{ "Patch", "500", "UnknownAfterChange", true, true },
		{ "Patch", "302", "UnknownAfterChange", true, true },
		{ "Patch", "501", "UnknownAfterChange", true, true },

		// A lost connection or a read timeout after the request was sent keeps the code of its own, which already is never repeated and says more.
		{ "Post", "lost", "ConnectionLostAfterChange", true, true },
		{ "Patch", "lost", "ConnectionLostAfterChange", true, true },
		{ "Put", "lost", "ConnectionLostAfterChange", true, true },
		{ "Delete", "lost", "ConnectionLostAfterChange", true, true },
		{ "Post", "read-timeout", "TimeoutAfterChange", true, true },
		{ "Patch", "read-timeout", "TimeoutAfterChange", true, true },

		// A refusal that proves that nothing ran (the impact is None) is the failure it always was, and a retry is safe.
		{ "Post", "429", "DeviceBusy", false, false },
		{ "Post", "409-in-use", "DeviceBusy", false, false },
		{ "Patch", "429", "DeviceBusy", false, false },
		{ "Patch", "409-in-use", "DeviceBusy", false, false },

		// A PUT and a DELETE are idempotent by design: a repeat leaves the same state, so the code stays the one a retry policy repeats.
		{ "Put", "503", "DeviceBusy", false, true },
		{ "Put", "500", "Unknown", false, true },
		{ "Put", "302", "ProtocolError", true, true },
		{ "Put", "429", "DeviceBusy", false, false },
		{ "Delete", "503", "DeviceBusy", false, true },
		{ "Delete", "500", "Unknown", false, true },
		{ "Delete", "302", "ProtocolError", true, true },
		{ "Delete", "409-in-use", "DeviceBusy", false, false },
	};

	// The exceptions that the client raises for a write, as the table of the package tests (RestConfErrorMapperTests.EveryStatus_IsClassified) reads them after the operation runner marked the write as sent: the type of the mapper, never
	// retriable by itself, and an impact that is Unknown for a status that does not say that the device refused, and None for a refusal that proves that nothing ran.
	private static NetTillerException AfterWrite(string status) => status switch
	{
		"503" => new DeviceBusyException("The device answered the write with status 503.") { IsRetriable = false, DeviceStateImpact = DeviceStateImpact.Unknown },
		"500" => new NetTillerException("The device answered the write with status 500.") { IsRetriable = false, DeviceStateImpact = DeviceStateImpact.Unknown },
		"302" => new DeviceProtocolException("The device answered the write with status 302.") { IsRetriable = false, DeviceStateImpact = DeviceStateImpact.Unknown },
		"501" => new DeviceUnsupportedException("The device answered the write with status 501.") { IsRetriable = false, DeviceStateImpact = DeviceStateImpact.Unknown },
		"lost" => new DeviceConnectionException("The connection was lost after the write was sent.") { IsRetriable = false, DeviceStateImpact = DeviceStateImpact.Unknown },
		"read-timeout" => new DeviceReadTimeoutException("The device did not answer the write in time.") { IsRetriable = false, DeviceStateImpact = DeviceStateImpact.Unknown },
		"429" => new DeviceBusyException("The device answered the write with status 429.") { IsRetriable = false, DeviceStateImpact = DeviceStateImpact.None },
		"409-in-use" => new DeviceBusyException("The device answered the write with status 409.") { IsRetriable = false, DeviceStateImpact = DeviceStateImpact.None },
		_ => throw new ArgumentOutOfRangeException(nameof(status)),
	};

	private static Task WriteAsync(IRestConfSteps steps, string verb, CancellationToken cancellationToken) => verb switch
	{
		"Put" => steps.PutAsync(new RestConfPutStepRequestV1("ietf-interfaces:interfaces", "{}"), cancellationToken),
		"Patch" => steps.PatchAsync(new RestConfPatchStepRequestV1("ietf-interfaces:interfaces", "{}"), cancellationToken),
		"Post" => steps.PostAsync(new RestConfPostStepRequestV1("ietf-interfaces:interfaces", "{}"), cancellationToken),
		_ => steps.DeleteAsync(new RestConfDeleteStepRequestV1("ietf-interfaces:interfaces"), cancellationToken),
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
		await using ServiceProvider provider = RestConfStepHost.Build(client);
		IRestConfSteps steps = RestConfStepHost.Steps(provider);

		// Act
		RestConfPutStepResultV1 first = await steps.PutAsync(new RestConfPutStepRequestV1(PATH, BODY), TestContext.Current.CancellationToken).ConfigureAwait(true);
		IReadOnlyDictionary<string, string> afterFirst = device.Data;
		RestConfPutStepResultV1 second = await steps.PutAsync(new RestConfPutStepRequestV1(PATH, BODY), TestContext.Current.CancellationToken).ConfigureAwait(true);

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
		await using ServiceProvider provider = RestConfStepHost.Build(client);
		IRestConfSteps steps = RestConfStepHost.Steps(provider);

		// Act
		RestConfPatchStepResultV1 first = await steps.PatchAsync(new RestConfPatchStepRequestV1(PATH, BODY), TestContext.Current.CancellationToken).ConfigureAwait(true);
		IReadOnlyDictionary<string, string> afterFirst = device.Data;
		RestConfPatchStepResultV1 second = await steps.PatchAsync(new RestConfPatchStepRequestV1(PATH, BODY), TestContext.Current.CancellationToken).ConfigureAwait(true);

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
		await using ServiceProvider provider = RestConfStepHost.Build(client);
		IRestConfSteps steps = RestConfStepHost.Steps(provider);

		// Act
		RestConfGetStepResultV1 first = await steps.GetAsync(new RestConfGetStepRequestV1(PATH), TestContext.Current.CancellationToken).ConfigureAwait(true);
		RestConfGetStepResultV1 second = await steps.GetAsync(new RestConfGetStepRequestV1(PATH), TestContext.Current.CancellationToken).ConfigureAwait(true);
		RestConfGetCapabilitiesStepResultV1 capabilities = await steps.GetCapabilitiesAsync(new RestConfGetCapabilitiesStepRequestV1(), TestContext.Current.CancellationToken).ConfigureAwait(true);
		RestConfGetCapabilitiesStepResultV1 again = await steps.GetCapabilitiesAsync(new RestConfGetCapabilitiesStepRequestV1(), TestContext.Current.CancellationToken).ConfigureAwait(true);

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
		await using ServiceProvider provider = RestConfStepHost.Build(client);
		IRestConfSteps steps = RestConfStepHost.Steps(provider);

		// Act
		RestConfDeleteStepResultV1 first = await steps.DeleteAsync(new RestConfDeleteStepRequestV1(PATH) { IgnoreMissing = true }, TestContext.Current.CancellationToken).ConfigureAwait(true);
		RestConfDeleteStepResultV1 ignored = await steps.DeleteAsync(new RestConfDeleteStepRequestV1(PATH) { IgnoreMissing = true }, TestContext.Current.CancellationToken).ConfigureAwait(true);
		(_, string code) = await RestConfStepHost.FailureOfAsync(() => steps.DeleteAsync(new RestConfDeleteStepRequestV1(PATH), TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.Equal((204, true, false), (first.StatusCode, first.Executed, first.AlreadyMissing));
		Assert.Equal((404, false, true), (ignored.StatusCode, ignored.Executed, ignored.AlreadyMissing));
		Assert.Equal("ConfigRejected", code);
		Assert.Empty(device.Data);
	}

	/// <summary>
	/// Verifies that a DELETE with <c>IgnoreMissing</c> does not hide a resource that is still there: the device refuses the delete for another reason, the read finds the resource, and the step fails with the code of the refusal and leaves the resource alone.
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
		await using ServiceProvider provider = RestConfStepHost.Build(client);

		// Act
		(_, string code) = await RestConfStepHost.FailureOfAsync(() => RestConfStepHost.Steps(provider).DeleteAsync(new RestConfDeleteStepRequestV1(PATH) { IgnoreMissing = true }, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.Equal("ConfigRejected", code);
		Assert.Equal(BODY, device.Data[PATH]);
	}

	/// <summary>
	/// Verifies that a POST is not safe to deliver again: the first run creates the child, and the second run is refused by the device with a conflict and fails as <c>ConfigRejected</c>, which a retry policy does not repeat; the device holds one child and the step did not
	/// read first to make the second run look like a success.
	/// </summary>
	[Fact(Timeout = 30_000)]
	public async Task PostAsync_RunTwice_FailsTheSecondTimeAndLeavesOneChild()
	{
		// Arrange
		(FakeRestConfDevice device, FakeRestConfClient client) = Served();
		await using ServiceProvider provider = RestConfStepHost.Build(client);
		IRestConfSteps steps = RestConfStepHost.Steps(provider);
		RestConfPostStepRequestV1 request = new("ietf-interfaces:interfaces", "eth0");

		// Act
		RestConfPostStepResultV1 first = await steps.PostAsync(request, TestContext.Current.CancellationToken).ConfigureAwait(true);
		(StepFailureException failure, string code) = await RestConfStepHost.FailureOfAsync(() => steps.PostAsync(request, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.Equal((201, true, "ietf-interfaces:interfaces/eth0"), (first.StatusCode, first.Executed, first.Location));
		Assert.Equal("ConfigRejected", code);
		Assert.True(NetTillerFailure.IsNonRetriable(failure));
		Assert.Single(device.Data);
		Assert.Equal([FakeRestConfClient.POST, FakeRestConfClient.POST], [.. client.Calls.Select(static call => call.Verb)]);
	}

	/// <summary>
	/// Verifies that a POST whose answer was lost is not delivered again blindly: a server error after the request was sent (500, or 503 which the client raises as a busy device) is reported as <c>UnknownAfterChange</c>, which is not retriable, so the workflow has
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
				? throw AfterWrite(status)
				: answer;
		};
		await using ServiceProvider provider = RestConfStepHost.Build(client);
		IRestConfSteps steps = RestConfStepHost.Steps(provider);

		// Act
		(StepFailureException failure, string code) = await RestConfStepHost.FailureOfAsync(() => steps.PostAsync(new RestConfPostStepRequestV1("ietf-interfaces:interfaces", "eth0"), TestContext.Current.CancellationToken)).ConfigureAwait(true);
		RestConfGetStepResultV1 look = await steps.GetAsync(new RestConfGetStepRequestV1("ietf-interfaces:interfaces/eth0"), TestContext.Current.CancellationToken).ConfigureAwait(true);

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
	/// <param name="verb">The write step.</param>
	/// <param name="status">The answer of the device, as <see cref="AfterWrite"/> shapes it.</param>
	/// <param name="expectedCode">The code of the reason.</param>
	/// <param name="notRetriable">Whether a retry policy that reads the code must not repeat the step.</param>
	/// <param name="token">Whether the reason carries the token that says that the device may have changed.</param>
	[Theory(Timeout = 30_000)]
	[MemberData(nameof(WriteFailures))]
	public async Task WriteSteps_ReportAFailureAfterTheWrite_WithACodeThatSaysWhetherARepeatIsSafe(string verb, string status, string expectedCode, bool notRetriable, bool token)
	{
		// Arrange
		FakeRestConfClient client = new FakeRestConfClient().Throws(AfterWrite(status));
		await using ServiceProvider provider = RestConfStepHost.Build(client);

		// Act
		(StepFailureException failure, string code) = await RestConfStepHost.FailureOfAsync(() => WriteAsync(RestConfStepHost.Steps(provider), verb, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.Equal(expectedCode, code);
		Assert.Equal(notRetriable, NetTillerFailure.IsNonRetriable(failure));
		Assert.Equal(token ? NetTillerRollbackOutcome.Unknown : NetTillerRollbackOutcome.NotNeeded, NetTillerFailure.GetRollbackOutcome(failure));
		Assert.Null(failure.InnerException);
		Assert.Single(client.Calls);
	}

	/// <summary>
	/// Verifies that no step sends more than one request that changes the device in one run, and that a write is never followed by a read except the one that <c>IgnoreMissing</c> asks for after a refusal: the steps do not retry by themselves.
	/// </summary>
	[Fact(Timeout = 30_000)]
	public async Task WriteSteps_SendOneRequestEach_AndRetryNothing()
	{
		// Arrange
		FakeRestConfClient client = new FakeRestConfClient().Throws(AfterWrite("503"));
		await using ServiceProvider provider = RestConfStepHost.Build(client);
		IRestConfSteps steps = RestConfStepHost.Steps(provider);

		// Act
		string[] codes = new string[4];
		string[] verbs = ["Put", "Patch", "Post", "Delete"];
		for (int index = 0; index < verbs.Length; index++)
		{
			(_, codes[index]) = await RestConfStepHost.FailureOfAsync(() => WriteAsync(steps, verbs[index], TestContext.Current.CancellationToken)).ConfigureAwait(true);
		}

		// Assert
		Assert.Equal([FakeRestConfClient.PUT, FakeRestConfClient.PATCH, FakeRestConfClient.POST, FakeRestConfClient.DELETE], [.. client.Calls.Select(static call => call.Verb)]);
		Assert.Equal(["DeviceBusy", "UnknownAfterChange", "UnknownAfterChange", "DeviceBusy"], codes);
	}
}
