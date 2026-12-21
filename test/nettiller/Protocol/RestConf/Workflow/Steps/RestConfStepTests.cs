// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using TestKitTime = GoldBull.NetTiller.Testing.ManualTimeProvider;

namespace GoldBull.NetTiller.Protocol.RestConf.Workflow.Steps;

/// <summary>
/// Tests of the six RESTCONF steps through the container that a host writes, against a fake client: each verb returns its contract result, a failure of the client becomes a <c>[NT:Code]</c> reason for every row of the error table, the steps that change the
/// device carry the rollback token after a write, the deadline is the step timeout, and the facade of <c>NetTiller.Workflow.Steps</c> does for them what it does for the built-in steps (scrubbing, the bound on the output and the policy on a connection override).
/// </summary>
/// <remarks>
/// <para>
/// The steps are resolved from the container the way the worker resolves them for each run, and called with the token of the test. No worker loop runs, because that needs a store. The client is a fake that records its calls and raises the exception
/// types that the real client raises (the real one is proven by the tests of the package), and the redelivery rules are in the tests of the idempotency.
/// </para>
/// </remarks>
public sealed class RestConfStepTests
{
	private const string PATH = "ietf-interfaces:interfaces";

	private const string INVALID_PATH = "[NT:Unsupported] The path is required; an empty path addresses the datastore.";

	private const string INVALID_BODY = "[NT:Unsupported] The body is required and must not be blank.";

	private const string BODY_TOO_LONG = "[NT:Unsupported] The body is longer than the 262,144 characters that a step accepts.";

	private const string INVALID_ENCODING = "[NT:Unsupported] The encoding is not one that the step knows (Json or Xml).";

	private const string CLIENT_REFUSED = "[NT:Unsupported] The RESTCONF client refused the request: check the path, the body, the encoding and the entity tag.";

	private const string NOT_REPEATED = "[NT:UnknownAfterChange] [NT:Rollback=Unknown] The request may have reached the device and the failure does not say whether it applied the change, so the step is not repeated blindly: read the device first.";

	private const string OUTPUT_TOO_LARGE = "The answer of the device is longer than the largest output that a step returns (NetTillerStepOptions.MaxOutputLength).";

	private static readonly string[] _verbs = ["Get", "Put", "Patch", "Post", "Delete", "GetCapabilities"];

	private static readonly string[] _writes = ["Put", "Patch", "Post", "Delete"];

	/// <summary>Gets the verbs, one theory row each.</summary>
	/// <value>The names of the six steps.</value>
	public static TheoryData<string> Verbs { get; } = [.. _verbs];

	/// <summary>Gets the verbs that change the device, one theory row each.</summary>
	/// <value>The names of the four write steps.</value>
	public static TheoryData<string> WriteVerbs { get; } = [.. _writes];

	/// <summary>Gets every row of the error table for every verb.</summary>
	/// <value>The verb, the kind of failure of the client and the code that the step reports.</value>
	public static TheoryData<string, string, string> ErrorTable
	{
		get
		{
			TheoryData<string, string, string> rows = [];
			(string Kind, string Code)[] table =
			[
				("unauthorized", "AuthFailed"),
				("forbidden", "AuthorizationDenied"),
				("too-big", "OutputLimitExceeded"),
				("busy", "DeviceBusy"),
				("unsupported", "Unsupported"),
				("config", "ConfigRejected"),
				("protocol", "ProtocolError"),
				("connect", "ConnectFailed"),
				("connect-timeout", "Timeout"),
				("read-timeout", "Timeout"),
				("read-timeout-after-write", "TimeoutAfterChange"),
				("connection-lost-after-write", "ConnectionLostAfterChange"),
				("lease-store", "LeaseStoreUnavailable"),
			];
			foreach (string verb in _verbs)
			{
				foreach ((string kind, string code) in table)
				{
					rows.Add(verb, kind, code);
				}
			}

			return rows;
		}
	}

	private static Exception Raise(string kind) => kind switch
	{
		"unauthorized" => new DeviceAuthenticationException("The device answered the request with status 401.") { IsDeviceRefusal = true, DeviceStateImpact = DeviceStateImpact.None },
		"forbidden" => new DeviceAuthorizationException("The device answered the request with status 403.") { DeviceStateImpact = DeviceStateImpact.None },
		"too-big" => new DeviceOutputLimitExceededException("The device answered the request with status 413.") { DeviceStateImpact = DeviceStateImpact.None },
		"busy" => new DeviceBusyException("The device answered the request with status 429.") { DeviceStateImpact = DeviceStateImpact.None },
		"unsupported" => new DeviceUnsupportedException("The device answered the request with status 405.") { DeviceStateImpact = DeviceStateImpact.None },
		"config" => new DeviceConfigException("The device answered the request with status 409.") { DeviceStateImpact = DeviceStateImpact.None },
		"protocol" => new DeviceProtocolException("The device answered the request with status 302.") { DeviceStateImpact = DeviceStateImpact.None },
		"connect" => new DeviceConnectionException("The connection to the device failed.") { DeviceStateImpact = DeviceStateImpact.None },
		"connect-timeout" => new DeviceConnectTimeoutException("The connection to the device timed out.") { DeviceStateImpact = DeviceStateImpact.None },
		"read-timeout" => new DeviceReadTimeoutException("The device did not answer in time.") { DeviceStateImpact = DeviceStateImpact.None },
		"read-timeout-after-write" => new DeviceReadTimeoutException("The device did not answer in time.") { IsRetriable = false, DeviceStateImpact = DeviceStateImpact.Unknown },
		"connection-lost-after-write" => new DeviceConnectionException("The connection to the device was lost.") { IsRetriable = false, DeviceStateImpact = DeviceStateImpact.Unknown },
		"lease-store" => new DeviceLeaseStoreException("The store of the leases is not reachable."),
		_ => throw new ArgumentOutOfRangeException(nameof(kind)),
	};

	private static Task Invoke(IRestConfSteps steps, string verb, CancellationToken token) => verb switch
	{
		"Get" => steps.GetAsync(new RestConfGetStepRequestV1(PATH), token),
		"Put" => steps.PutAsync(new RestConfPutStepRequestV1(PATH, "{}"), token),
		"Patch" => steps.PatchAsync(new RestConfPatchStepRequestV1(PATH, "{}"), token),
		"Post" => steps.PostAsync(new RestConfPostStepRequestV1(PATH, "{}"), token),
		"Delete" => steps.DeleteAsync(new RestConfDeleteStepRequestV1(PATH), token),
		"GetCapabilities" => steps.GetCapabilitiesAsync(new RestConfGetCapabilitiesStepRequestV1(), token),
		_ => throw new ArgumentOutOfRangeException(nameof(verb)),
	};

	private static ServiceProvider Host(FakeRestConfClient client, string? key = null, Action<NetTillerOptions>? configure = null, TimeProvider? time = null, Action<ServiceCollection>? services = null, bool sshSession = false)
		=> RestConfStepHost.Build(client, key, configure, time, services, sshSession);

	private static void LimitOutput(ServiceCollection services, int length)
		=> services.AddOptions<NetTillerStepOptions>().Configure(options => options.MaxOutputLength = length);

	private static RestConfResponse Json(int status, string content, string? etag = null)
		=> new() { StatusCode = status, Found = true, ETag = etag, Payload = new RestConfPayload { Encoding = RestConfEncoding.Json, Content = content } };

	#region Reads

	/// <summary>
	/// Verifies that the read sends a GET with the path, the encoding and the datastore of the request to the configured device, without credentials or a port of its own, and returns the status, the body, its encoding and the entity tag.
	/// </summary>
	[Fact(Timeout = 30_000)]
	public async Task GetAsync_SendsTheRequestToTheConfiguredDevice_AndReturnsTheAnswer()
	{
		// Arrange
		FakeRestConfClient client = new FakeRestConfClient().Returns(Json(200, """{"interfaces":{}}""", "\"v1\""));
		await using ServiceProvider provider = Host(client);

		// Act
		RestConfGetStepResultV1 result = await RestConfStepHost.Steps(provider).GetAsync(
			new RestConfGetStepRequestV1(PATH) { Encoding = RestConfStepEncoding.Xml, Datastore = "ietf-datastores:operational" },
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		FakeRestConfClient.Call call = Assert.Single(client.Calls);
		Assert.Equal(FakeRestConfClient.GET, call.Verb);
		Assert.Equal(RestConfStepHost.HOST, call.Target.Host);
		Assert.Null(call.Target.Port);
		Assert.Null(call.Target.Credentials);
		Assert.Equal(PATH, call.Request!.Path);
		Assert.Equal(RestConfEncoding.Xml, call.Request.Encoding);
		Assert.Equal("ietf-datastores:operational", call.Request.Datastore);
		Assert.Null(call.Request.Body);
		Assert.False(call.Request.DryRun);
		Assert.Equal(200, result.StatusCode);
		Assert.True(result.Found);
		Assert.Equal("""{"interfaces":{}}""", result.Body);
		Assert.Equal(RestConfStepEncoding.Json, result.Encoding);
		Assert.Equal("\"v1\"", result.ETag);
	}

	/// <summary>
	/// Verifies that a resource that does not exist is an answer and not a failure, that an answer without data has no body, and that the empty path addresses the datastore.
	/// </summary>
	[Fact(Timeout = 30_000)]
	public async Task GetAsync_ForAMissingResourceAndAnEmptyAnswer_ReturnsThemAsResults()
	{
		// Arrange
		FakeRestConfClient client = new FakeRestConfClient().Returns(new RestConfResponse { StatusCode = 404, Found = false });
		await using ServiceProvider provider = Host(client);
		IRestConfSteps steps = RestConfStepHost.Steps(provider);

		// Act
		RestConfGetStepResultV1 missing = await steps.GetAsync(new RestConfGetStepRequestV1(PATH), TestContext.Current.CancellationToken).ConfigureAwait(true);
		_ = client.Returns(new RestConfResponse { StatusCode = 204, Found = true });
		RestConfGetStepResultV1 empty = await steps.GetAsync(new RestConfGetStepRequestV1(string.Empty), TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal(404, missing.StatusCode);
		Assert.False(missing.Found);
		Assert.Null(missing.Body);
		Assert.Null(missing.Encoding);
		Assert.Equal(204, empty.StatusCode);
		Assert.True(empty.Found);
		Assert.Null(empty.Body);
		Assert.Equal(string.Empty, client.Calls[1].Request!.Path);
	}

	/// <summary>
	/// Verifies that the capabilities step asks the client for the capabilities of the configured device and returns them, with the lists, the modules and the flag of the truncation.
	/// </summary>
	[Fact(Timeout = 30_000)]
	public async Task GetCapabilitiesAsync_ReturnsWhatTheDeviceSays()
	{
		// Arrange
		FakeRestConfClient client = new()
		{
			CapabilitiesHandler = static (_, _) => Task.FromResult(new RestConfCapabilities
			{
				Capabilities = ["urn:ietf:params:restconf:capability:depth:1.0", "urn:ietf:params:restconf:capability:fields:1.0"],
				Modules = [new RestConfModule { Name = "ietf-interfaces", Revision = "2018-02-20", Namespace = "urn:ietf:params:xml:ns:yang:ietf-interfaces" }, new RestConfModule { Name = "vendor-extras" }],
				Datastores = ["ietf-datastores:operational"],
				YangLibraryVersion = "2019-01-04",
				Truncated = true,
			}),
		};
		await using ServiceProvider provider = Host(client);

		// Act
		RestConfGetCapabilitiesStepResultV1 result = await RestConfStepHost.Steps(provider).GetCapabilitiesAsync(new RestConfGetCapabilitiesStepRequestV1(), TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		FakeRestConfClient.Call call = Assert.Single(client.Calls);
		Assert.Equal("GetCapabilities", call.Verb);
		Assert.Equal(RestConfStepHost.HOST, call.Target.Host);
		Assert.Equal(["urn:ietf:params:restconf:capability:depth:1.0", "urn:ietf:params:restconf:capability:fields:1.0"], result.Capabilities);
		Assert.Equal([new RestConfStepModuleV1("ietf-interfaces", "2018-02-20", "urn:ietf:params:xml:ns:yang:ietf-interfaces"), new RestConfStepModuleV1("vendor-extras")], result.Modules);
		Assert.Equal(["ietf-datastores:operational"], result.Datastores);
		Assert.Equal("2019-01-04", result.YangLibraryVersion);
		Assert.True(result.Truncated);
	}

	/// <summary>
	/// Verifies that an answer in XML is returned as XML, and that an answer in an encoding that the contract does not know is a failure of the step and not a document that is read in the wrong encoding.
	/// </summary>
	[Fact(Timeout = 30_000)]
	public async Task GetAsync_ReturnsTheEncodingOfTheAnswer_AndRefusesOneThatIsUnknown()
	{
		// Arrange
		FakeRestConfClient client = new FakeRestConfClient().Returns(new RestConfResponse { StatusCode = 200, Found = true, Payload = new RestConfPayload { Encoding = RestConfEncoding.Xml, Content = "<a/>" } });
		await using ServiceProvider provider = Host(client);
		IRestConfSteps steps = RestConfStepHost.Steps(provider);

		// Act
		RestConfGetStepResultV1 xml = await steps.GetAsync(new RestConfGetStepRequestV1(PATH), TestContext.Current.CancellationToken).ConfigureAwait(true);
		_ = client.Returns(new RestConfResponse { StatusCode = 200, Found = true, Payload = new RestConfPayload { Encoding = (RestConfEncoding)9, Content = "?" } });
		(_, string code) = await RestConfStepHost.FailureOfAsync(() => steps.GetAsync(new RestConfGetStepRequestV1(PATH), TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.Equal((RestConfStepEncoding.Xml, "<a/>"), (xml.Encoding, xml.Body));
		Assert.Equal("Unknown", code);
	}

	#endregion

	#region Writes

	/// <summary>
	/// Verifies that each write sends its own method with the path, the body in its encoding, the entity tag and the datastore, and returns the status, the tag and the data of the answer; the steps that create or replace also report the location.
	/// </summary>
	[Fact(Timeout = 30_000)]
	public async Task WriteSteps_SendTheirMethodWithTheRequest_AndReturnTheAnswer()
	{
		// Arrange
		FakeRestConfClient client = new FakeRestConfClient().Returns(Json(201, """{"ok":true}""", "\"v2\"") with { Location = "/restconf/data/interfaces/interface=eth0" });
		await using ServiceProvider provider = Host(client);
		IRestConfSteps steps = RestConfStepHost.Steps(provider);
		CancellationToken token = TestContext.Current.CancellationToken;

		// Act
		RestConfPutStepResultV1 put = await steps.PutAsync(new RestConfPutStepRequestV1(PATH, "<a/>") { Encoding = RestConfStepEncoding.Xml, IfMatch = "\"v1\"", Datastore = "ietf-datastores:running" }, token).ConfigureAwait(true);
		RestConfPatchStepResultV1 patch = await steps.PatchAsync(new RestConfPatchStepRequestV1(PATH, "{}"), token).ConfigureAwait(true);
		RestConfPostStepResultV1 post = await steps.PostAsync(new RestConfPostStepRequestV1(PATH, "{}"), token).ConfigureAwait(true);
		RestConfDeleteStepResultV1 delete = await steps.DeleteAsync(new RestConfDeleteStepRequestV1(PATH), token).ConfigureAwait(true);

		// Assert
		Assert.Equal(["Put", "Patch", "Post", "Delete"], [.. client.Calls.Select(static call => call.Verb)]);
		RestConfRequest sent = client.Calls[0].Request!;
		Assert.Equal(PATH, sent.Path);
		Assert.Equal(RestConfEncoding.Xml, sent.Body!.Encoding);
		Assert.Equal("<a/>", sent.Body.Content);
		Assert.Equal("\"v1\"", sent.IfMatch);
		Assert.Equal("ietf-datastores:running", sent.Datastore);
		Assert.Equal(RestConfEncoding.Json, client.Calls[1].Request!.Body!.Encoding);
		Assert.Null(client.Calls[3].Request!.Body);
		Assert.All(client.Calls, static call => Assert.False(call.Request!.DryRun));
		Assert.Equal((201, true, "\"v2\"", """{"ok":true}""", RestConfStepEncoding.Json), (put.StatusCode, put.Executed, put.ETag, put.Body, put.Encoding));
		Assert.Equal((201, true, "\"v2\"", """{"ok":true}"""), (patch.StatusCode, patch.Executed, patch.ETag, patch.Body));
		Assert.Equal((201, true, "/restconf/data/interfaces/interface=eth0"), (post.StatusCode, post.Executed, post.Location));
		Assert.Equal((201, true, false, null), (delete.StatusCode, delete.Executed, delete.AlreadyMissing, delete.PlannedText));
	}

	/// <summary>
	/// Verifies the dry run: the request reaches the client with the flag, the client reports what it would send and no status, and the step reports no execution, the plan, and status zero.
	/// </summary>
	/// <param name="verb">The write step.</param>
	[Theory(Timeout = 30_000)]
	[MemberData(nameof(WriteVerbs))]
	public async Task WriteSteps_WhenTheRequestIsADryRun_ReportThePlanAndNoExecution(string verb)
	{
		// Arrange
		FakeRestConfClient client = new FakeRestConfClient().Returns(new RestConfResponse { PlannedText = "A plan that names the resource." });
		await using ServiceProvider provider = Host(client);
		IRestConfSteps steps = RestConfStepHost.Steps(provider);
		CancellationToken token = TestContext.Current.CancellationToken;

		// Act
		(int status, bool executed, string? plan) = verb switch
		{
			"Put" => PlanOfPut(await steps.PutAsync(new RestConfPutStepRequestV1(PATH, "{}") { DryRun = true }, token).ConfigureAwait(true)),
			"Patch" => PlanOfPatch(await steps.PatchAsync(new RestConfPatchStepRequestV1(PATH, "{}") { DryRun = true }, token).ConfigureAwait(true)),
			"Post" => PlanOfPost(await steps.PostAsync(new RestConfPostStepRequestV1(PATH, "{}") { DryRun = true }, token).ConfigureAwait(true)),
			_ => PlanOfDelete(await steps.DeleteAsync(new RestConfDeleteStepRequestV1(PATH) { DryRun = true }, token).ConfigureAwait(true)),
		};

		// Assert
		Assert.True(Assert.Single(client.Calls).Request!.DryRun);
		Assert.Equal((0, false, "A plan that names the resource."), (status, executed, plan));

		static (int, bool, string?) PlanOfPut(RestConfPutStepResultV1 result) => (result.StatusCode, result.Executed, result.PlannedText);
		static (int, bool, string?) PlanOfPatch(RestConfPatchStepResultV1 result) => (result.StatusCode, result.Executed, result.PlannedText);
		static (int, bool, string?) PlanOfPost(RestConfPostStepResultV1 result) => (result.StatusCode, result.Executed, result.PlannedText);
		static (int, bool, string?) PlanOfDelete(RestConfDeleteStepResultV1 result) => (result.StatusCode, result.Executed, result.PlannedText);
	}

	#endregion

	#region Request

	/// <summary>
	/// Verifies that a request that holds no path, or a write that holds no body, a blank body or an encoding that is not one of the two, is refused as <c>Unsupported</c> with a fixed text before the client is called, and that the failure carries no rollback token: nothing
	/// was sent. A request that was read back from the workflow history can hold such a value, because a missing member of a stored record reads as <see langword="null"/>.
	/// </summary>
	/// <param name="verb">The step.</param>
	/// <param name="problem">What is wrong with the request.</param>
	/// <param name="expected">The reason that the step reports.</param>
	[Theory(Timeout = 30_000)]
	[InlineData("Get", "path", INVALID_PATH)]
	[InlineData("Put", "path", INVALID_PATH)]
	[InlineData("Patch", "path", INVALID_PATH)]
	[InlineData("Post", "path", INVALID_PATH)]
	[InlineData("Delete", "path", INVALID_PATH)]
	[InlineData("Put", "body", INVALID_BODY)]
	[InlineData("Patch", "body", INVALID_BODY)]
	[InlineData("Post", "body", INVALID_BODY)]
	[InlineData("Put", "blank", INVALID_BODY)]
	[InlineData("Patch", "blank", INVALID_BODY)]
	[InlineData("Post", "blank", INVALID_BODY)]
	[InlineData("Put", "long", BODY_TOO_LONG)]
	[InlineData("Patch", "long", BODY_TOO_LONG)]
	[InlineData("Post", "long", BODY_TOO_LONG)]
	[InlineData("Get", "encoding", INVALID_ENCODING)]
	[InlineData("Put", "encoding", INVALID_ENCODING)]
	[InlineData("Patch", "encoding", INVALID_ENCODING)]
	[InlineData("Post", "encoding", INVALID_ENCODING)]
	[InlineData("Delete", "encoding", INVALID_ENCODING)]
	public async Task Steps_WithARequestTheyCannotUse_RefuseItBeforeCallingTheClient(string verb, string problem, string expected)
	{
		// Arrange
		FakeRestConfClient client = new();
		await using ServiceProvider provider = Host(client);
		IRestConfSteps steps = RestConfStepHost.Steps(provider);
		CancellationToken token = TestContext.Current.CancellationToken;
		string? path = problem == "path" ? null : PATH;
		string? body = problem switch
		{
			"body" => null,
			"blank" => "  ",
			"long" => new string('x', RestConfStepConstants.MAX_BODY_LENGTH + 1),
			_ => "{}",
		};
		RestConfStepEncoding unknown = (RestConfStepEncoding)7;

		// Act
		(StepFailureException failure, string code) = await RestConfStepHost.FailureOfAsync(() => verb switch
		{
			"Get" => steps.GetAsync(new RestConfGetStepRequestV1(path!) { Encoding = problem == "encoding" ? unknown : null }, token),
			"Put" => steps.PutAsync(new RestConfPutStepRequestV1(path!, body!) { Encoding = problem == "encoding" ? unknown : RestConfStepEncoding.Json }, token),
			"Patch" => steps.PatchAsync(new RestConfPatchStepRequestV1(path!, body!) { Encoding = problem == "encoding" ? unknown : RestConfStepEncoding.Json }, token),
			"Post" => steps.PostAsync(new RestConfPostStepRequestV1(path!, body!) { Encoding = problem == "encoding" ? unknown : RestConfStepEncoding.Json }, token),
			_ => steps.DeleteAsync(new RestConfDeleteStepRequestV1(path!) { Encoding = problem == "encoding" ? unknown : null }, token),
		}).ConfigureAwait(true);

		// Assert
		Assert.Equal("Unsupported", code);
		Assert.Equal(expected, failure.Message);
		Assert.Null(failure.InnerException);
		Assert.Equal(NetTillerRollbackOutcome.NotNeeded, NetTillerFailure.GetRollbackOutcome(failure));
		Assert.Empty(client.Calls);
	}

	/// <summary>
	/// Verifies the bound of the body: a body of exactly the largest length is sent, and the empty path is a path.
	/// </summary>
	[Fact(Timeout = 30_000)]
	public async Task PutAsync_AcceptsABodyOfTheLargestLength()
	{
		// Arrange
		FakeRestConfClient client = new FakeRestConfClient().Returns(new RestConfResponse { StatusCode = 204, Found = true });
		await using ServiceProvider provider = Host(client);
		string longest = new('x', RestConfStepConstants.MAX_BODY_LENGTH);

		// Act
		RestConfPutStepResultV1 result = await RestConfStepHost.Steps(provider).PutAsync(new RestConfPutStepRequestV1(string.Empty, longest), TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.True(result.Executed);
		Assert.Equal(longest, Assert.Single(client.Calls).Request!.Body!.Content);
	}

	/// <summary>
	/// Verifies that a request that the client refuses (it raises an <see cref="ArgumentException"/>, as it does for a path or a body that it cannot send, an entity tag that is not strong, or the delete of a datastore) is reported as <c>Unsupported</c> with a fixed
	/// text that repeats nothing of the request or of the exception, with no rollback token, and that it is not the unclassified and retriable failure that an unmapped exception would be.
	/// </summary>
	/// <param name="verb">The step.</param>
	[Theory(Timeout = 30_000)]
	[InlineData("Get")]
	[InlineData("Put")]
	[InlineData("Patch")]
	[InlineData("Post")]
	[InlineData("Delete")]
	public async Task Steps_WhenTheClientRefusesTheRequest_ReportItAsUnsupportedWithAFixedText(string verb)
	{
		// Arrange
		FakeRestConfClient client = new FakeRestConfClient().Throws(new ArgumentException($"The path is not valid: {RestConfStepHost.PASSWORD}/{PATH}"));
		await using ServiceProvider provider = Host(client);

		// Act
		(StepFailureException failure, string code) = await RestConfStepHost.FailureOfAsync(() => Invoke(RestConfStepHost.Steps(provider), verb, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.Equal("Unsupported", code);
		Assert.Equal(CLIENT_REFUSED, failure.Message);
		Assert.DoesNotContain(RestConfStepHost.PASSWORD, failure.Message, StringComparison.Ordinal);
		Assert.Null(failure.InnerException);
		Assert.Equal(NetTillerRollbackOutcome.NotNeeded, NetTillerFailure.GetRollbackOutcome(failure));
		Assert.True(NetTillerFailure.IsNonRetriable(failure));
	}

	/// <summary>
	/// Verifies that a missing request is refused by every step.
	/// </summary>
	/// <param name="verb">The step.</param>
	[Theory(Timeout = 30_000)]
	[MemberData(nameof(Verbs))]
	public async Task Steps_WithNoRequest_Throw(string verb)
	{
		// Arrange
		await using ServiceProvider provider = Host(new FakeRestConfClient());
		IRestConfSteps steps = RestConfStepHost.Steps(provider);
		CancellationToken token = TestContext.Current.CancellationToken;

		// Act
		ArgumentNullException refused = await Assert.ThrowsAsync<ArgumentNullException>(() => verb switch
		{
			"Get" => steps.GetAsync(null!, token),
			"Put" => steps.PutAsync(null!, token),
			"Patch" => steps.PatchAsync(null!, token),
			"Post" => steps.PostAsync(null!, token),
			"Delete" => steps.DeleteAsync(null!, token),
			_ => steps.GetCapabilitiesAsync(null!, token),
		}).ConfigureAwait(true);

		// Assert
		Assert.Equal("request", refused.ParamName);
	}

	#endregion

	#region Failure mapping

	/// <summary>
	/// Verifies, for every step and every row of the error table, that the exception that the client raises is reported with the code that the failure mapper of NetTiller gives it, as a reason that has no inner exception and holds the scrubbed message and nothing of the request.
	/// </summary>
	/// <param name="verb">The step.</param>
	/// <param name="kind">The failure of the client.</param>
	/// <param name="expected">The code of the reason.</param>
	[Theory(Timeout = 30_000)]
	[MemberData(nameof(ErrorTable))]
	public async Task Steps_MapTheFailuresOfTheClient_ToTheCodesOfTheErrorTable(string verb, string kind, string expected)
	{
		// Arrange
		FakeRestConfClient client = new FakeRestConfClient().Throws(Raise(kind));
		await using ServiceProvider provider = Host(client);

		// Act
		(StepFailureException failure, string code) = await RestConfStepHost.FailureOfAsync(() => Invoke(RestConfStepHost.Steps(provider), verb, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.Equal(expected, code);
		Assert.StartsWith($"[NT:{expected}] ", failure.Message, StringComparison.Ordinal);
		Assert.Null(failure.InnerException);
		Assert.DoesNotContain(PATH, failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the secrets of the credential domain are removed from the message of a failure of the client, as for every step of NetTiller.
	/// </summary>
	[Fact(Timeout = 30_000)]
	public async Task GetAsync_WhenTheMessageOfTheClientHoldsASecret_TheReasonHoldsNone()
	{
		// Arrange
		FakeRestConfClient client = new FakeRestConfClient().Throws(new DeviceConfigException($"The device said {RestConfStepHost.PASSWORD} at the path."));
		await using ServiceProvider provider = Host(client);

		// Act
		(StepFailureException failure, _) = await RestConfStepHost.FailureOfAsync(() => RestConfStepHost.Steps(provider).GetAsync(new RestConfGetStepRequestV1(PATH), TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.DoesNotContain(RestConfStepHost.PASSWORD, failure.Message, StringComparison.Ordinal);
		Assert.Contains("The device said", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies the token that tells a workflow whether the device may have changed: a write that fails after the point of no return carries <c>[NT:Rollback=Unknown]</c>, a refusal of the device that proved that it holds nothing of the write does not, and a read never does.
	/// </summary>
	/// <param name="verb">The step.</param>
	[Theory(Timeout = 30_000)]
	[MemberData(nameof(Verbs))]
	public async Task Steps_CarryTheRollbackTokenOnlyAfterAWriteThatMayHaveChangedTheDevice(string verb)
	{
		// Arrange
		bool writes = _writes.Contains(verb);
		FakeRestConfClient afterWrite = new FakeRestConfClient().Throws(new DeviceProtocolException("The device answered with status 302.") { DeviceStateImpact = DeviceStateImpact.Unknown });
		FakeRestConfClient refused = new FakeRestConfClient().Throws(new DeviceConfigException("The device answered with status 409.") { DeviceStateImpact = DeviceStateImpact.None });
		await using ServiceProvider providerAfterWrite = Host(afterWrite);
		await using ServiceProvider providerRefused = Host(refused);

		// Act
		(StepFailureException afterWriteFailure, _) = await RestConfStepHost.FailureOfAsync(() => Invoke(RestConfStepHost.Steps(providerAfterWrite), verb, TestContext.Current.CancellationToken)).ConfigureAwait(true);
		(StepFailureException refusedFailure, _) = await RestConfStepHost.FailureOfAsync(() => Invoke(RestConfStepHost.Steps(providerRefused), verb, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.Equal(writes ? NetTillerRollbackOutcome.Unknown : NetTillerRollbackOutcome.NotNeeded, NetTillerFailure.GetRollbackOutcome(afterWriteFailure));
		Assert.Equal(NetTillerRollbackOutcome.NotNeeded, NetTillerFailure.GetRollbackOutcome(refusedFailure));
	}

	/// <summary>
	/// Verifies that an answer of the device with a server error to a POST or a PATCH, which the client reports as a plain failure that is retriable, is reported as <c>UnknownAfterChange</c> (not retriable, with the rollback token), because the device may have applied
	/// the change and a repeat would apply a POST twice; for the other steps the code stays <c>Unknown</c>, as a repeat is safe for them.
	/// </summary>
	/// <param name="verb">The step.</param>
	/// <param name="changed">Whether the step reports that the change may have been applied.</param>
	[Theory(Timeout = 30_000)]
	[InlineData("Get", false)]
	[InlineData("Put", false)]
	[InlineData("Patch", true)]
	[InlineData("Post", true)]
	[InlineData("Delete", false)]
	public async Task Steps_WhenTheDeviceAnswersWithAServerError_ReportTheChangeAsUnknownOnlyWhereARepeatIsNotSafe(string verb, bool changed)
	{
		// Arrange
		FakeRestConfClient client = new FakeRestConfClient().Throws(new NetTillerException("The device answered the request with status 500.") { IsRetriable = false, DeviceStateImpact = DeviceStateImpact.Unknown });
		await using ServiceProvider provider = Host(client);

		// Act
		(StepFailureException failure, string code) = await RestConfStepHost.FailureOfAsync(() => Invoke(RestConfStepHost.Steps(provider), verb, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.Equal(changed ? "UnknownAfterChange" : "Unknown", code);
		if (changed)
		{
			Assert.Equal(NOT_REPEATED, failure.Message);
			Assert.True(NetTillerFailure.IsNonRetriable(failure));
			Assert.Equal(NetTillerRollbackOutcome.Unknown, NetTillerFailure.GetRollbackOutcome(failure));
		}
		else
		{
			Assert.False(NetTillerFailure.IsNonRetriable(failure));
		}
	}

	/// <summary>
	/// Verifies that a server error that the client raised before anything was sent (it says that the device is untouched) is not turned into a change of the device by a POST or a PATCH.
	/// </summary>
	[Fact(Timeout = 30_000)]
	public async Task PostAsync_WhenTheServerErrorLeftTheDeviceUntouched_StaysAnOrdinaryFailure()
	{
		// Arrange
		FakeRestConfClient client = new FakeRestConfClient().Throws(new NetTillerException("The device could not be asked.") { DeviceStateImpact = DeviceStateImpact.None });
		await using ServiceProvider provider = Host(client);

		// Act
		(StepFailureException failure, string code) = await RestConfStepHost.FailureOfAsync(() => RestConfStepHost.Steps(provider).PostAsync(new RestConfPostStepRequestV1(PATH, "{}"), TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.Equal("Unknown", code);
		Assert.Equal(NetTillerRollbackOutcome.NotNeeded, NetTillerFailure.GetRollbackOutcome(failure));
	}

	#endregion

	#region Output

	/// <summary>
	/// Verifies that the secrets of the credential domain are removed from every text of an answer that the device controls: the data, the entity tag, the location, the plan and the lists of the capabilities.
	/// </summary>
	[Fact(Timeout = 30_000)]
	public async Task Steps_ScrubTheSecretsOfTheDomain_FromEveryTextOfTheAnswer()
	{
		// Arrange
		string secret = RestConfStepHost.PASSWORD;
		FakeRestConfClient client = new FakeRestConfClient().Returns(Json(201, $$"""{"password":"{{secret}}"}""", $"\"{secret}\"") with { Location = $"/restconf/data/{secret}", PlannedText = $"PUT with {secret}" });
		client.CapabilitiesHandler = (_, _) => Task.FromResult(new RestConfCapabilities
		{
			Capabilities = [$"urn:{secret}"],
			Modules = [new RestConfModule { Name = $"m-{secret}", Revision = $"r-{secret}", Namespace = $"n-{secret}" }],
			Datastores = [$"d-{secret}"],
			YangLibraryVersion = $"v-{secret}",
		});
		await using ServiceProvider provider = Host(client);
		IRestConfSteps steps = RestConfStepHost.Steps(provider);
		CancellationToken token = TestContext.Current.CancellationToken;

		// Act
		RestConfGetStepResultV1 get = await steps.GetAsync(new RestConfGetStepRequestV1(PATH), token).ConfigureAwait(true);
		RestConfPostStepResultV1 post = await steps.PostAsync(new RestConfPostStepRequestV1(PATH, "{}"), token).ConfigureAwait(true);
		RestConfGetCapabilitiesStepResultV1 capabilities = await steps.GetCapabilitiesAsync(new RestConfGetCapabilitiesStepRequestV1(), token).ConfigureAwait(true);

		// Assert
		string[] texts = [get.Body!, get.ETag!, post.Body!, post.ETag!, post.Location!, post.PlannedText!, .. capabilities.Capabilities, .. capabilities.Datastores, capabilities.YangLibraryVersion!, .. capabilities.Modules.SelectMany(static module => new[] { module.Name, module.Revision!, module.Namespace! })];
		Assert.Equal(12, texts.Length);
		Assert.All(texts, static text => Assert.DoesNotContain(RestConfStepHost.PASSWORD, text, StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that data that is larger than the largest output of the credential domain is a failure and not a document that was cut: the code is <c>OutputLimitExceeded</c>, the text does not hold the data, and a write carries the rollback token because it was done.
	/// </summary>
	/// <param name="verb">The step.</param>
	[Theory(Timeout = 30_000)]
	[InlineData("Get")]
	[InlineData("Put")]
	[InlineData("Patch")]
	[InlineData("Post")]
	public async Task Steps_WhenTheDataIsLargerThanTheLimit_FailWithoutCuttingIt(string verb)
	{
		// Arrange
		string large = $$"""{"data":"{{new string('x', 200)}}"}""";
		FakeRestConfClient client = new FakeRestConfClient().Returns(Json(200, large));
		await using ServiceProvider provider = Host(client, services: static services => LimitOutput(services, 100));

		// Act
		(StepFailureException failure, string code) = await RestConfStepHost.FailureOfAsync(() => Invoke(RestConfStepHost.Steps(provider), verb, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.Equal("OutputLimitExceeded", code);
		Assert.Equal(verb == "Get" ? $"[NT:OutputLimitExceeded] {OUTPUT_TOO_LARGE}" : $"[NT:OutputLimitExceeded] [NT:Rollback=Unknown] {OUTPUT_TOO_LARGE}", failure.Message);
		Assert.Equal(verb == "Get" ? NetTillerRollbackOutcome.NotNeeded : NetTillerRollbackOutcome.Unknown, NetTillerFailure.GetRollbackOutcome(failure));
		Assert.DoesNotContain("xxx", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that data that fits the limit exactly is returned whole, and that the capabilities that are larger than the limit are a failure too.
	/// </summary>
	[Fact(Timeout = 30_000)]
	public async Task Steps_ReturnDataThatFitsTheLimit_AndRefuseCapabilitiesThatDoNot()
	{
		// Arrange
		string exact = new('y', 100);
		FakeRestConfClient client = new FakeRestConfClient().Returns(Json(200, exact));
		client.CapabilitiesHandler = static (_, _) => Task.FromResult(new RestConfCapabilities { Capabilities = [.. Enumerable.Range(0, 20).Select(static index => $"urn:capability:{index:D8}")] });
		await using ServiceProvider provider = Host(client, services: static services => LimitOutput(services, 100));
		IRestConfSteps steps = RestConfStepHost.Steps(provider);

		// Act
		RestConfGetStepResultV1 fits = await steps.GetAsync(new RestConfGetStepRequestV1(PATH), TestContext.Current.CancellationToken).ConfigureAwait(true);
		(StepFailureException failure, string code) = await RestConfStepHost.FailureOfAsync(() => steps.GetCapabilitiesAsync(new RestConfGetCapabilitiesStepRequestV1(), TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.Equal(exact, fits.Body);
		Assert.Equal("OutputLimitExceeded", code);
		Assert.Equal($"[NT:OutputLimitExceeded] {OUTPUT_TOO_LARGE}", failure.Message);
	}

	#endregion

	#region Delete of a missing resource

	/// <summary>
	/// Verifies that a delete that the device refuses is a success when the request ignores a missing resource and a read of the same path finds nothing: nothing was deleted, the status is 404, and the result says that the resource was already missing.
	/// </summary>
	[Fact(Timeout = 30_000)]
	public async Task DeleteAsync_WithIgnoreMissing_WhenTheResourceIsGone_IsASuccessThatSaysSo()
	{
		// Arrange
		FakeRestConfClient client = new();
		client.Handler = (call, _) => call.Verb == FakeRestConfClient.DELETE
			? Task.FromException<RestConfResponse>(new DeviceConfigException("The device answered the delete with status 404.") { DeviceStateImpact = DeviceStateImpact.None })
			: Task.FromResult(new RestConfResponse { StatusCode = 404, Found = false });
		await using ServiceProvider provider = Host(client);

		// Act
		RestConfDeleteStepResultV1 result = await RestConfStepHost.Steps(provider).DeleteAsync(
			new RestConfDeleteStepRequestV1(PATH) { IgnoreMissing = true, Datastore = "ietf-datastores:running", Encoding = RestConfStepEncoding.Xml },
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal((404, false, true, null), (result.StatusCode, result.Executed, result.AlreadyMissing, result.PlannedText));
		Assert.Equal([FakeRestConfClient.DELETE, FakeRestConfClient.GET], [.. client.Calls.Select(static call => call.Verb)]);
		RestConfRequest read = client.Calls[1].Request!;
		Assert.Equal(PATH, read.Path);
		Assert.Equal("ietf-datastores:running", read.Datastore);
		Assert.Equal(RestConfEncoding.Xml, read.Encoding);
		Assert.Null(read.Body);
	}

	/// <summary>
	/// Verifies that the original failure is kept when the refusal was not about a missing resource: the read finds the resource, the read fails, or the failure is not the refusal of a request.
	/// </summary>
	/// <param name="case">What the read does, or the other failure.</param>
	[Theory(Timeout = 30_000)]
	[InlineData("found")]
	[InlineData("read-fails")]
	[InlineData("busy")]
	public async Task DeleteAsync_WithIgnoreMissing_WhenTheResourceIsNotKnownToBeGone_KeepsTheOriginalFailure(string @case)
	{
		// Arrange
		FakeRestConfClient client = new();
		client.Handler = (call, _) =>
		{
			if (call.Verb == FakeRestConfClient.DELETE)
			{
				return Task.FromException<RestConfResponse>(@case == "busy"
					? new DeviceBusyException("The device answered the delete with status 429.") { DeviceStateImpact = DeviceStateImpact.None }
					: new DeviceConfigException("The device answered the delete with status 409.") { DeviceStateImpact = DeviceStateImpact.None });
			}

			return @case == "read-fails"
				? Task.FromException<RestConfResponse>(new DeviceProtocolException("The device answered the read with status 302."))
				: Task.FromResult(Json(200, "{}"));
		};
		await using ServiceProvider provider = Host(client);

		// Act
		(StepFailureException failure, string code) = await RestConfStepHost.FailureOfAsync(() => RestConfStepHost.Steps(provider).DeleteAsync(new RestConfDeleteStepRequestV1(PATH) { IgnoreMissing = true }, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.Equal(@case == "busy" ? "DeviceBusy" : "ConfigRejected", code);
		Assert.Equal(@case == "busy" ? 1 : 2, client.Calls.Count);
	}

	/// <summary>
	/// Verifies that a delete that is refused without <c>IgnoreMissing</c> fails and reads nothing.
	/// </summary>
	[Fact(Timeout = 30_000)]
	public async Task DeleteAsync_WithoutIgnoreMissing_FailsOnAMissingResourceAndReadsNothing()
	{
		// Arrange
		FakeRestConfClient client = new FakeRestConfClient().Throws(new DeviceConfigException("The device answered the delete with status 404.") { DeviceStateImpact = DeviceStateImpact.None });
		await using ServiceProvider provider = Host(client);

		// Act
		(_, string code) = await RestConfStepHost.FailureOfAsync(() => RestConfStepHost.Steps(provider).DeleteAsync(new RestConfDeleteStepRequestV1(PATH), TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.Equal("ConfigRejected", code);
		Assert.Single(client.Calls);
	}

	#endregion

	#region Deadline and cancellation

	/// <summary>
	/// Verifies that a device that never answers ends the step as <c>Timeout</c> at the step timeout of the credential domain, on the clock of the host, with the fixed text of the deadline, and that a step that changes the device carries the rollback token.
	/// </summary>
	/// <param name="verb">The step.</param>
	[Theory(Timeout = 30_000)]
	[MemberData(nameof(Verbs))]
	public async Task Steps_WhenTheDeviceNeverAnswers_EndAsTimeoutAtTheStepTimeoutOfTheDomain(string verb)
	{
		// Arrange
		TestKitTime time = new();
		FakeRestConfClient client = new FakeRestConfClient().Hangs();
		await using ServiceProvider provider = Host(client, time: time, services: static services => services.AddOptions<NetTillerStepOptions>().Configure(static options => options.StepTimeout = TimeSpan.FromSeconds(10)));

		// Act
		Task running = Invoke(RestConfStepHost.Steps(provider), verb, TestContext.Current.CancellationToken);
		time.Advance(TimeSpan.FromSeconds(10));
		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => running.WaitAsync(TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		bool writes = _writes.Contains(verb);
		Assert.Equal(writes ? "[NT:Timeout] [NT:Rollback=Unknown] The step exceeded its timeout of 00:00:10." : "[NT:Timeout] The step exceeded its timeout of 00:00:10.", failure.Message);
		Assert.Null(failure.InnerException);
		Assert.Equal(_writes.Contains(verb) ? NetTillerRollbackOutcome.Unknown : NetTillerRollbackOutcome.NotNeeded, NetTillerFailure.GetRollbackOutcome(failure));
	}

	/// <summary>
	/// Verifies that the engine's own cancellation is not a failure of the step: the client sees the token as cancelled, and the exception that reaches the engine carries its token, so that the engine delivers the work again.
	/// </summary>
	/// <param name="verb">The step.</param>
	[Theory(Timeout = 30_000)]
	[MemberData(nameof(Verbs))]
	public async Task Steps_WhenTheEngineCancels_RaiseTheCancellationAndNotAFailure(string verb)
	{
		// Arrange
		FakeRestConfClient client = new FakeRestConfClient().Hangs();
		await using ServiceProvider provider = Host(client);
		using CancellationTokenSource engine = new();

		// Act
		Task running = Invoke(RestConfStepHost.Steps(provider), verb, engine.Token);
		await engine.CancelAsync().ConfigureAwait(true);
		OperationCanceledException canceled = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => running.WaitAsync(TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.Equal(engine.Token, canceled.CancellationToken);
	}

	#endregion

	#region Connection

	/// <summary>
	/// Verifies that a request that names another host is refused by the policy of the credential domain with <c>Unsupported</c> before the client is called, and is passed on to the client, without credentials, when the domain allows overrides.
	/// </summary>
	[Fact(Timeout = 30_000)]
	public async Task Steps_ApplyThePolicyOfTheDomainToAnOverrideOfTheConnection()
	{
		// Arrange
		FakeRestConfClient refusing = new();
		FakeRestConfClient allowing = new FakeRestConfClient().Returns(new RestConfResponse { StatusCode = 200, Found = true });
		await using ServiceProvider closed = Host(refusing);
		await using ServiceProvider open = Host(allowing, services: static services => services.AddOptions<NetTillerStepOptions>().Configure(static options => options.AllowRequestConnectionOverride = true));
		RestConfGetStepRequestV1 other = new(PATH, new DeviceConnectionOverrideV2("other.example.com", 8443));

		// Act
		(StepFailureException failure, string code) = await RestConfStepHost.FailureOfAsync(() => RestConfStepHost.Steps(closed).GetAsync(other, TestContext.Current.CancellationToken)).ConfigureAwait(true);
		_ = await RestConfStepHost.Steps(open).GetAsync(other, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal("Unsupported", code);
		Assert.Equal(NetTillerRollbackOutcome.NotNeeded, NetTillerFailure.GetRollbackOutcome(failure));
		Assert.Empty(refusing.Calls);
		DeviceTarget target = Assert.Single(allowing.Calls).Target;
		Assert.Equal("other.example.com", target.Host);
		Assert.Equal(8443, target.Port);
		Assert.Null(target.Credentials);
	}

	/// <summary>
	/// Verifies what a request that names a port makes of the policy in the domains that a host builds, which decides whether <c>Connection</c> can be used at all with the default policy: the port is compared with the port that the session protocol of the domain
	/// uses, and not with the port that RESTCONF uses. With no session protocol the domain knows no port, so any port that a request names is an override. With SSH as the session protocol the request that names 443 is an override and is refused, while the request
	/// that names 22 is not an override and is resolved to the configured target, which RESTCONF reaches on its own port (the target holds no port, so the client takes 443). A port that the domain configures is not an override either.
	/// </summary>
	/// <param name="ssh">Whether the domain has the SSH protocol as its session protocol.</param>
	/// <param name="port">The port that the request names.</param>
	/// <param name="configuredPort">The port that the credential domain configures, or <see langword="null"/> for none.</param>
	/// <param name="refused">Whether the step is refused as <c>Unsupported</c> with the default policy.</param>
	[Theory(Timeout = 30_000)]
	[InlineData(false, 443, null, true)]
	[InlineData(true, 443, null, true)]
	[InlineData(true, 22, null, false)]
	[InlineData(false, 8443, 8443, false)]
	[InlineData(true, 8443, 8443, false)]
	public async Task Steps_CompareThePortOfARequest_WithThePortOfTheSessionProtocolOfTheDomain(bool ssh, int port, int? configuredPort, bool refused)
	{
		// Arrange
		FakeRestConfClient client = new FakeRestConfClient().Returns(new RestConfResponse { StatusCode = 200, Found = true });
		await using ServiceProvider provider = Host(client, configure: options => options.Port = configuredPort, sshSession: ssh);
		RestConfGetStepRequestV1 request = new(PATH, new DeviceConnectionOverrideV2(Port: port));

		// Act
		Task<RestConfGetStepResultV1> call = RestConfStepHost.Steps(provider).GetAsync(request, TestContext.Current.CancellationToken);

		// Assert
		if (refused)
		{
			(StepFailureException failure, string code) = await RestConfStepHost.FailureOfAsync(() => call).ConfigureAwait(true);
			Assert.Equal("Unsupported", code);
			Assert.Contains("port", failure.Message, StringComparison.Ordinal);
			Assert.Empty(client.Calls);
		}
		else
		{
			_ = await call.ConfigureAwait(true);
			Assert.Null(Assert.Single(client.Calls).Target.Port);
		}
	}

	/// <summary>
	/// Verifies that a domain that has the SSH protocol as its session protocol, and the RESTCONF protocol beside it, builds the context of the steps and runs them, and that a keyed credential domain resolves its own steps and reaches its own client.
	/// </summary>
	[Fact(Timeout = 30_000)]
	public async Task Steps_OfAKeyedDomainWithBothProtocols_ReachTheClientOfThatDomain()
	{
		// Arrange
		FakeRestConfClient client = new FakeRestConfClient().Returns(new RestConfResponse { StatusCode = 200, Found = true });
		await using ServiceProvider provider = Host(client, RestConfStepHost.KEY, sshSession: true);

		// Act
		RestConfGetStepResultV1 result = await RestConfStepHost.Steps(provider, RestConfStepHost.KEY).GetAsync(new RestConfGetStepRequestV1(PATH), TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.True(result.Found);
		Assert.Equal(RestConfStepHost.HOST, Assert.Single(client.Calls).Target.Host);
	}

	#endregion
}
