// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Protocol.RestConf.Loopback;

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// Tests of the failure that each status and each transport failure becomes.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RestConfErrorMapperTests
{
	private const string HOST = "device.invalid";

	private const string LIST = "ex:interfaces";

	private const string ETH0 = LIST + "/interface=eth0";

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	private static RestConfContractHarness Harness(Action<RestConfOptions>? options = null)
	{
		RestConfContractHarness harness = new(options);
		harness.Server.Data.DefineList("interface", "name");
		harness.Server.Data.Seed("""{"ex:interfaces":{"interface":[{"name":"eth0","mtu":1500}]}}""");
		return harness;
	}

	private static RestConfPayload Entry() => new() { Encoding = RestConfEncoding.Json, Content = """{"ex:interface":[{"name":"eth0","mtu":9000}]}""" };

	// Every path of the client that sends a request.
	private static async Task CallAsync(RestConfContractHarness harness, string call)
	{
		RestConfClient client = harness.Client;
		DeviceTarget target = harness.Target(HOST);
		switch (call)
		{
			case "GET" or "discovery":
				_ = await client.GetAsync(target, new() { Path = ETH0 }, Token);
				break;
			case "PUT":
				_ = await client.PutAsync(target, new() { Path = ETH0, Body = Entry() }, Token);
				break;
			case "PATCH":
				_ = await client.PatchAsync(target, new() { Path = ETH0, Body = Entry() }, Token);
				break;
			case "POST":
				_ = await client.PostAsync(target, new() { Path = LIST, Body = Entry() }, Token);
				break;
			case "DELETE":
				_ = await client.DeleteAsync(target, new() { Path = ETH0 }, Token);
				break;
			case "edits":
				_ = await client.PatchEditsAsync(target, new() { Path = LIST, Edits = [new() { EditId = "a", Operation = RestConfEditOperation.Delete, Target = "/interface=eth0" }] }, Token);
				break;
			case "invoke":
				_ = await client.InvokeOperationAsync(target, new() { Path = "example-ops:reboot" }, Token);
				break;
			case "detect":
				_ = await client.DetectDeviceTypeAsync(target, Token);
				break;
			case "capabilities":
				_ = await client.GetCapabilitiesAsync(target, Token);
				break;
			default:
				await using (await client.OpenAsync(target, Token))
				{
				}

				break;
		}
	}

	/// <summary>
	/// Verifies the kind, the retriability and the state impact of each status, and that a refused request is sent once.
	/// </summary>
	/// <param name="method">The method.</param>
	/// <param name="status">The status.</param>
	/// <param name="tag">The error tag of the body, or <see langword="null"/> for the tag that goes with the status.</param>
	/// <param name="type">The type of the failure.</param>
	/// <param name="kind">The kind of the failure.</param>
	/// <param name="retriable">Whether it is retriable. Core makes no write retriable once it was sent.</param>
	/// <param name="impact">What the failure says about the state of the device.</param>
	[Theory]
	[InlineData("GET", 201, null, typeof(DeviceProtocolException), NetTillerFailureKind.ProtocolError, false, DeviceStateImpact.Unknown)]
	[InlineData("GET", 302, null, typeof(DeviceProtocolException), NetTillerFailureKind.ProtocolError, false, DeviceStateImpact.Unknown)]
	[InlineData("PUT", 302, null, typeof(DeviceProtocolException), NetTillerFailureKind.ProtocolError, false, DeviceStateImpact.Unknown)]
	[InlineData("GET", 400, null, typeof(DeviceConfigException), NetTillerFailureKind.ConfigRejected, false, DeviceStateImpact.None)]
	[InlineData("PUT", 400, null, typeof(DeviceConfigException), NetTillerFailureKind.ConfigRejected, false, DeviceStateImpact.None)]
	[InlineData("GET", 400, "too-big", typeof(DeviceOutputLimitExceededException), NetTillerFailureKind.OutputLimitExceeded, false, DeviceStateImpact.Unknown)]
	[InlineData("GET", 401, null, typeof(DeviceAuthenticationException), NetTillerFailureKind.AuthenticationFailed, false, DeviceStateImpact.None)]
	[InlineData("PUT", 401, null, typeof(DeviceAuthenticationException), NetTillerFailureKind.AuthenticationFailed, false, DeviceStateImpact.None)]
	[InlineData("GET", 403, null, typeof(DeviceAuthorizationException), NetTillerFailureKind.AuthorizationDenied, false, DeviceStateImpact.None)]
	[InlineData("PUT", 403, null, typeof(DeviceAuthorizationException), NetTillerFailureKind.AuthorizationDenied, false, DeviceStateImpact.None)]
	[InlineData("PUT", 404, null, typeof(DeviceConfigException), NetTillerFailureKind.ConfigRejected, false, DeviceStateImpact.None)]
	[InlineData("PUT", 405, null, typeof(DeviceUnsupportedException), NetTillerFailureKind.Unsupported, false, DeviceStateImpact.None)]
	[InlineData("GET", 406, null, typeof(DeviceUnsupportedException), NetTillerFailureKind.Unsupported, false, DeviceStateImpact.None)]
	[InlineData("PATCH", 415, null, typeof(DeviceUnsupportedException), NetTillerFailureKind.Unsupported, false, DeviceStateImpact.None)]
	[InlineData("GET", 501, null, typeof(DeviceUnsupportedException), NetTillerFailureKind.Unsupported, false, DeviceStateImpact.None)]
	[InlineData("PUT", 501, null, typeof(DeviceUnsupportedException), NetTillerFailureKind.Unsupported, false, DeviceStateImpact.Unknown)]
	[InlineData("POST", 409, "data-exists", typeof(DeviceConfigException), NetTillerFailureKind.ConfigRejected, false, DeviceStateImpact.None)]
	[InlineData("POST", 409, "resource-denied", typeof(DeviceConfigException), NetTillerFailureKind.ConfigRejected, false, DeviceStateImpact.None)]
	[InlineData("PUT", 409, "invalid-value", typeof(DeviceConfigException), NetTillerFailureKind.ConfigRejected, false, DeviceStateImpact.None)]
	[InlineData("DELETE", 409, "data-missing", typeof(DeviceConfigException), NetTillerFailureKind.ConfigRejected, false, DeviceStateImpact.None)]
	[InlineData("GET", 409, "in-use", typeof(DeviceBusyException), NetTillerFailureKind.DeviceBusy, true, DeviceStateImpact.None)]
	[InlineData("PUT", 409, "in-use", typeof(DeviceBusyException), NetTillerFailureKind.DeviceBusy, false, DeviceStateImpact.None)]
	[InlineData("PATCH", 409, "lock-denied", typeof(DeviceBusyException), NetTillerFailureKind.DeviceBusy, false, DeviceStateImpact.None)]
	[InlineData("PUT", 412, null, typeof(DeviceConfigException), NetTillerFailureKind.ConfigRejected, false, DeviceStateImpact.None)]
	[InlineData("GET", 413, null, typeof(DeviceOutputLimitExceededException), NetTillerFailureKind.OutputLimitExceeded, false, DeviceStateImpact.None)]
	[InlineData("PUT", 413, null, typeof(DeviceOutputLimitExceededException), NetTillerFailureKind.OutputLimitExceeded, false, DeviceStateImpact.None)]
	[InlineData("GET", 418, null, typeof(DeviceProtocolException), NetTillerFailureKind.ProtocolError, false, DeviceStateImpact.None)]
	[InlineData("PUT", 422, null, typeof(DeviceConfigException), NetTillerFailureKind.ConfigRejected, false, DeviceStateImpact.None)]
	[InlineData("GET", 429, null, typeof(DeviceBusyException), NetTillerFailureKind.DeviceBusy, true, DeviceStateImpact.None)]
	[InlineData("PUT", 429, null, typeof(DeviceBusyException), NetTillerFailureKind.DeviceBusy, false, DeviceStateImpact.None)]
	[InlineData("GET", 500, null, typeof(NetTillerException), NetTillerFailureKind.Unknown, false, DeviceStateImpact.Unknown)]
	[InlineData("PUT", 500, null, typeof(NetTillerException), NetTillerFailureKind.Unknown, false, DeviceStateImpact.Unknown)]
	[InlineData("GET", 502, null, typeof(NetTillerException), NetTillerFailureKind.Unknown, false, DeviceStateImpact.Unknown)]
	[InlineData("GET", 503, null, typeof(DeviceBusyException), NetTillerFailureKind.DeviceBusy, true, DeviceStateImpact.None)]
	[InlineData("PUT", 503, null, typeof(DeviceBusyException), NetTillerFailureKind.DeviceBusy, false, DeviceStateImpact.Unknown)]
	public async Task EveryStatus_IsClassified(string method, int status, string? tag, Type type, NetTillerFailureKind kind, bool retriable, DeviceStateImpact impact)
	{
		await using RestConfContractHarness harness = Harness();
		harness.Server.Faults.Add(RestConfFault.Status(status, tag));

		NetTillerException failure = await Assert.ThrowsAnyAsync<NetTillerException>(() => CallAsync(harness, method));

		Assert.IsType(type, failure);
		Assert.Equal((kind, retriable, impact), (failure.FailureKind, failure.IsRetriable, failure.DeviceStateImpact));
		Assert.Contains($"status {status}", failure.Message, StringComparison.Ordinal);
		_ = Assert.Single(harness.Server.Received);
	}

	/// <summary>
	/// Verifies that a refusal says the device is untouched only where its status and tags prove it.
	/// </summary>
	/// <param name="call">The call.</param>
	/// <param name="status">The status.</param>
	/// <param name="tag">The error tag, or <see langword="null"/> for the tag that goes with the status.</param>
	/// <param name="impact">What the failure says about the state of the device.</param>
	[Theory]
	[InlineData("PUT", 413, "too-big", DeviceStateImpact.None)]
	[InlineData("PUT", 400, "too-big", DeviceStateImpact.Unknown)]
	[InlineData("PUT", 409, "partial-operation", DeviceStateImpact.Unknown)]
	[InlineData("PUT", 400, "rollback-failed", DeviceStateImpact.Unknown)]
	[InlineData("PUT", 401, "partial-operation", DeviceStateImpact.Unknown)]
	[InlineData("GET", 403, "rollback-failed", DeviceStateImpact.Unknown)]
	[InlineData("edits", 409, "partial-operation", DeviceStateImpact.Unknown)]
	[InlineData("edits", 409, "data-exists", DeviceStateImpact.None)]
	[InlineData("invoke", 400, null, DeviceStateImpact.Unknown)]
	[InlineData("invoke", 409, "in-use", DeviceStateImpact.Unknown)]
	[InlineData("invoke", 412, null, DeviceStateImpact.Unknown)]
	[InlineData("invoke", 422, null, DeviceStateImpact.Unknown)]
	[InlineData("invoke", 429, null, DeviceStateImpact.Unknown)]
	[InlineData("invoke", 401, null, DeviceStateImpact.None)]
	[InlineData("invoke", 403, null, DeviceStateImpact.None)]
	[InlineData("invoke", 404, null, DeviceStateImpact.None)]
	[InlineData("invoke", 405, null, DeviceStateImpact.None)]
	[InlineData("invoke", 415, null, DeviceStateImpact.None)]
	public async Task ARefusal_SaysNothingWasAppliedOnlyWhereTheStatusProvesIt(string call, int status, string? tag, DeviceStateImpact impact)
	{
		await using RestConfContractHarness harness = Harness();
		harness.Server.Faults.Add(RestConfFault.Status(status, tag));

		NetTillerException failure = await Assert.ThrowsAnyAsync<NetTillerException>(() => CallAsync(harness, call));

		Assert.Equal(impact, failure.DeviceStateImpact);
	}

	/// <summary>
	/// Verifies that a 401 on any request is a refused authentication that counts toward a lockout.
	/// </summary>
	/// <param name="call">The call.</param>
	[Theory]
	[InlineData("discovery")]
	[InlineData("open")]
	[InlineData("capabilities")]
	[InlineData("GET")]
	[InlineData("PUT")]
	[InlineData("PATCH")]
	[InlineData("POST")]
	[InlineData("DELETE")]
	[InlineData("edits")]
	[InlineData("invoke")]
	[InlineData("detect")]
	public async Task A401OnEveryCallPath_IsAuthenticationFailed(string call)
	{
		await using RestConfContractHarness harness = Harness(call == "discovery" ? static options => options.RootPath = null : null);
		harness.Server.Faults.Add(RestConfFault.Status(401));

		DeviceAuthenticationException failure = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => CallAsync(harness, call));

		Assert.True(failure.IsDeviceRefusal);
		Assert.False(failure.IsRetriable);
		Assert.Equal(DeviceStateImpact.None, failure.DeviceStateImpact);
		_ = Assert.Single(harness.Server.Received);
	}

	/// <summary>
	/// Verifies that a 403 on any request that must be answered is a denied authorization.
	/// </summary>
	/// <param name="call">The call.</param>
	[Theory]
	[InlineData("discovery")]
	[InlineData("capabilities")]
	[InlineData("GET")]
	[InlineData("PUT")]
	[InlineData("edits")]
	[InlineData("invoke")]
	public async Task A403OnEveryCallPath_IsAuthorizationDenied(string call)
	{
		await using RestConfContractHarness harness = Harness(call == "discovery" ? static options => options.RootPath = null : null);
		harness.Server.Faults.Add(RestConfFault.Status(403));

		_ = await Assert.ThrowsAsync<DeviceAuthorizationException>(() => CallAsync(harness, call));
	}

	/// <summary>
	/// Verifies that the probe, which reads the root resource, reports the refusal.
	/// </summary>
	/// <param name="status">The status.</param>
	/// <param name="type">The name of the type of the failure.</param>
	[Theory]
	[InlineData(401, nameof(DeviceAuthenticationException))]
	[InlineData(403, nameof(DeviceAuthorizationException))]
	[InlineData(503, nameof(DeviceBusyException))]
	[InlineData(404, nameof(DeviceProtocolException))]
	public async Task AProbe_ReportsTheStatusOfTheRootRead(int status, string type)
	{
		await using RestConfContractHarness harness = Harness();
		harness.Server.Faults.Add(RestConfFault.Status(status));

		DeviceProbeResult result = await harness.Client.ProbeAsync(harness.Target(HOST), Token);

		Assert.Equal((false, type), (result.Connected, result.ErrorKind));
	}

	/// <summary>
	/// Verifies that a device that refuses the library read leaves the device type unknown.
	/// </summary>
	/// <param name="status">The status.</param>
	[Theory]
	[InlineData(403)]
	[InlineData(429)]
	[InlineData(500)]
	public async Task ADetection_OfADeviceThatRefuses_IsUnknown(int status)
	{
		await using RestConfContractHarness harness = Harness();
		harness.Server.Faults.Add(RestConfFault.Status(status));

		Core.Detection.DeviceTypeDetectionResult result = await harness.Client.DetectDeviceTypeAsync(harness.Target(HOST), Token);

		Assert.Null(result.BestMatch);
	}

	/// <summary>
	/// Verifies that a body that is no errors document never replaces the status.
	/// </summary>
	/// <param name="status">The status.</param>
	/// <param name="contentType">The content type.</param>
	/// <param name="body">The body.</param>
	/// <param name="type">The type of the failure.</param>
	[Theory]
	[InlineData(403, "text/html", "<html>canary</html>", typeof(DeviceAuthorizationException))]
	[InlineData(409, "application/yang-data+json", "{canary", typeof(DeviceConfigException))]
	[InlineData(503, "application/yang-data+xml", "<canary", typeof(DeviceBusyException))]
	public async Task AnUnreadableErrorBody_KeepsTheStatus(int status, string contentType, string body, Type type)
	{
		await using RestConfContractHarness harness = Harness();
		harness.Server.Faults.Add(RestConfFault.ErrorBody(status, body, contentType));

		NetTillerException failure = await Assert.ThrowsAnyAsync<NetTillerException>(() => CallAsync(harness, "PUT"));

		Assert.IsType(type, failure);
		Assert.DoesNotContain("canary", failure.ToString(), StringComparison.Ordinal);
		Assert.Empty(failure.GetRestConfErrors());
	}

	/// <summary>
	/// Verifies that an error body over the limit is dropped and the status still says what failed.
	/// </summary>
	/// <param name="method">The method.</param>
	/// <param name="status">The status.</param>
	/// <param name="type">The type of the failure.</param>
	[Theory]
	[InlineData("GET", 401, typeof(DeviceAuthenticationException))]
	[InlineData("PUT", 403, typeof(DeviceAuthorizationException))]
	[InlineData("PUT", 409, typeof(DeviceConfigException))]
	public async Task AnErrorBodyOverTheLimit_KeepsTheStatus(string method, int status, Type type)
	{
		await using RestConfContractHarness harness = Harness(static options => options.MaxResponseBytes = 64);
		harness.Server.Faults.Add(RestConfFault.ErrorBody(status, new string(' ', 1000)));

		NetTillerException failure = await Assert.ThrowsAnyAsync<NetTillerException>(() => CallAsync(harness, method));

		Assert.IsType(type, failure);
	}

	/// <summary>
	/// Verifies that a refused credential counts even when the body of the answer is cut off.
	/// </summary>
	[Fact]
	public async Task ARefusedCredential_WithABodyThatIsCut_KeepsTheStatus()
	{
		using CutHandler handler = new();
		using RestConfHttpExchange exchange = new(handler, new RestConfOptions(), TimeProvider.System);

		RestConfMessage answer = await exchange.SendAsync(new() { Method = HttpMethod.Put, Address = new Uri("https://device.invalid/restconf/data") }, Token);

		Assert.Equal((401, 0), (answer.StatusCode, answer.Body.Length));
	}

	/// <summary>
	/// Verifies that a patch status decides between a busy device, a refused patch and a failed server.
	/// </summary>
	/// <param name="status">The status.</param>
	/// <param name="tag">The global error tag.</param>
	/// <param name="type">The type of the failure.</param>
	/// <param name="impact">What the failure says about the state of the device.</param>
	[Theory]
	[InlineData(409, "in-use", typeof(DeviceBusyException), DeviceStateImpact.None)]
	[InlineData(409, "data-exists", typeof(RestConfPatchException), DeviceStateImpact.None)]
	[InlineData(409, "partial-operation", typeof(RestConfPatchException), DeviceStateImpact.Unknown)]
	[InlineData(422, "rollback-failed", typeof(RestConfPatchException), DeviceStateImpact.Unknown)]
	[InlineData(400, "too-big", typeof(DeviceOutputLimitExceededException), DeviceStateImpact.Unknown)]
	[InlineData(500, "operation-failed", typeof(NetTillerException), DeviceStateImpact.Unknown)]
	[InlineData(200, "operation-failed", typeof(RestConfPatchException), DeviceStateImpact.Unknown)]
	public async Task APatchStatusWithErrors_IsClassifiedByTheStatusAndTheTags(int status, string tag, Type type, DeviceStateImpact impact)
	{
		await using RestConfContractHarness harness = Harness();
		harness.Server.Faults.Add(RestConfFault.ErrorBody(
			status, "{\"ietf-yang-patch:yang-patch-status\":{\"patch-id\":\"patch\",\"errors\":{\"error\":[{\"error-type\":\"application\",\"error-tag\":\"" + tag + "\"}]}}}"));

		NetTillerException failure = await Assert.ThrowsAnyAsync<NetTillerException>(() => CallAsync(harness, "edits"));

		Assert.IsType(type, failure);
		Assert.Equal(impact, failure.DeviceStateImpact);
		Assert.Contains(tag, failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a connection that is not ready within the deadline is a connect timeout, with the device untouched.
	/// </summary>
	[Fact]
	public async Task ADeadlineBeforeTheConnection_IsAConnectTimeout()
	{
		RestConfOptions options = new() { RequestTimeout = TimeSpan.FromMilliseconds(100) };

		// The handler of the exchange, which starts no HTTP span that a test beside this one would see.
		using SocketsHttpHandler handler = RestConfHttpExchange.CreateHandler(options);
		handler.ConnectCallback = static async (_, cancellationToken) =>
		{
			// Only the deadline ends this.
			await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
			return Stream.Null;
		};
		using RestConfHttpExchange exchange = new(handler, options, TimeProvider.System);

		DeviceConnectTimeoutException failure = await Assert.ThrowsAsync<DeviceConnectTimeoutException>(
			() => exchange.SendAsync(new() { Method = HttpMethod.Put, Address = new Uri("https://device.invalid/restconf/data") }, Token));

		Assert.Equal((true, DeviceStateImpact.None), (failure.IsRetriable, failure.DeviceStateImpact));
	}

	// A 401 whose body ends in a failure of the connection.
	private sealed class CutHandler : HttpMessageHandler
	{
		protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
			Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.Unauthorized) { Content = new StreamContent(new CutStream()) });
	}

	private sealed class CutStream : MemoryStream
	{
		public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) => throw new IOException("cut");

		public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) => throw new IOException("cut");

		public override int Read(byte[] buffer, int offset, int count) => throw new IOException("cut");
	}
}
