// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Protocol.RestConf.Loopback;

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// Tests of <see cref="IRestConfClient.InvokeOperationAsync"/> (RFC 8040 sections 3.6 and 4.4.2) over the loopback server.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RestConfOperationInvokeTests
{
	private const string HOST = "device.invalid";

	private const string OUTPUT = """{"ex:output":{"ok":true}}""";

	private static readonly RestConfPayload _input = new() { Encoding = RestConfEncoding.Json, Content = """{"ex:input":{"target":"a"}}""" };

	private static RestConfContractHarness Harness(Action<RestConfOptions>? options = null)
	{
		RestConfContractHarness harness = new(options);
		harness.Server.Operations["ex:ping"] = OUTPUT;
		harness.Server.Operations["ex:reboot"] = null;
		return harness;
	}

	private static Task<RestConfResponse> InvokeAsync(RestConfContractHarness harness, RestConfRequest request) =>
		harness.Client.InvokeOperationAsync(harness.Target(HOST), request, TestContext.Current.CancellationToken);

	/// <summary>
	/// Verifies that an operation receives its input and returns its output.
	/// </summary>
	[Fact]
	public async Task AnOperation_ReturnsItsOutput()
	{
		await using RestConfContractHarness harness = Harness();

		RestConfResponse response = await InvokeAsync(harness, new() { Path = "ex:ping", Body = _input });

		Assert.Equal((200, true), (response.StatusCode, response.Found));
		Assert.Equal(OUTPUT, response.Payload!.Content);
		RestConfReceived received = Assert.Single(harness.Server.Received);
		Assert.Equal(("POST", $"https://{HOST}/restconf/operations/ex:ping"), (received.Method, received.Address.AbsoluteUri));
		Assert.Equal(("application/yang-data+json", _input.Content), (received.ContentType, received.Body));
	}

	/// <summary>
	/// Verifies that an operation without input sends no body, and that 204 is an empty output.
	/// </summary>
	[Fact]
	public async Task NoInputAndNoOutput_AreEmpty()
	{
		await using RestConfContractHarness harness = Harness();

		RestConfResponse response = await InvokeAsync(harness, new() { Path = "ex:reboot" });

		Assert.Equal((204, true), (response.StatusCode, response.Found));
		Assert.Null(response.Payload);
		RestConfReceived received = Assert.Single(harness.Server.Received);
		Assert.Equal((null, string.Empty), (received.ContentType, received.Body));
	}

	/// <summary>
	/// Verifies that an input in XML is sent as XML.
	/// </summary>
	[Fact]
	public async Task AnXmlInput_IsSent()
	{
		await using RestConfContractHarness harness = Harness();

		_ = await InvokeAsync(harness, new() { Path = "ex:reboot", Body = new() { Encoding = RestConfEncoding.Xml, Content = """<input xmlns="urn:loopback:ex"/>""" } });

		Assert.Equal("application/yang-data+xml", Assert.Single(harness.Server.Received).ContentType);
	}

	/// <summary>
	/// Verifies that a body that is not the <c>input</c> of the operation is refused before anything is connected.
	/// </summary>
	/// <param name="encoding">The encoding.</param>
	/// <param name="content">The body.</param>
	[Theory]
	[InlineData(RestConfEncoding.Json, """{"target":"canary"}""")]
	[InlineData(RestConfEncoding.Json, """{"other:input":{"a":"canary"}}""")]
	[InlineData(RestConfEncoding.Json, """{"ex:input":{},"canary":1}""")]
	[InlineData(RestConfEncoding.Xml, """<canary xmlns="urn:x"/>""")]
	public async Task ABodyThatIsNotTheInput_IsRefused(RestConfEncoding encoding, string content)
	{
		await using RestConfContractHarness harness = Harness();

		ArgumentException refusal = await Assert.ThrowsAsync<ArgumentException>(() => InvokeAsync(harness, new() { Path = "ex:ping", Body = new() { Encoding = encoding, Content = content } }));

		Assert.DoesNotContain("canary", refusal.Message, StringComparison.Ordinal);
		Assert.Equal(0, harness.Server.ConnectionsOpened);
	}

	/// <summary>
	/// Verifies that an output that cannot be read fails the invocation, with a device that may have changed.
	/// </summary>
	/// <param name="what">What is wrong with the output.</param>
	[Theory]
	[InlineData("malformed")]
	[InlineData("too large")]
	[InlineData("cut")]
	public async Task AnUnreadableOutput_FailsWithAnUnknownImpact(string what)
	{
		await using RestConfContractHarness harness = Harness();
		harness.Server.Faults.Add(what switch
		{
			"malformed" => RestConfFault.MalformedBody,
			"too large" => RestConfFault.BodyOfLength(RestConfOptions.DEFAULT_MAX_RESPONSE_BYTES + 1),
			_ => RestConfFault.CutBody,
		});

		NetTillerException failure = await Assert.ThrowsAnyAsync<NetTillerException>(() => InvokeAsync(harness, new() { Path = "ex:ping" }));

		Assert.Equal(DeviceStateImpact.Unknown, failure.DeviceStateImpact);
	}

	/// <summary>
	/// Verifies that a failed invocation is sent once, and that a write that failed may have changed the device.
	/// </summary>
	[Fact]
	public async Task AFailedInvocation_IsNotRepeated()
	{
		await using RestConfContractHarness harness = Harness();
		harness.Server.Faults.Add(RestConfFault.Status(503));

		DeviceProtocolException failure = await Assert.ThrowsAsync<DeviceProtocolException>(() => InvokeAsync(harness, new() { Path = "ex:reboot" }));

		Assert.Equal(DeviceStateImpact.Unknown, failure.DeviceStateImpact);
		_ = Assert.Single(harness.Server.Received);
	}

	/// <summary>
	/// Verifies that an operation that the request declares and the options name as read-only is a read, which the write gate is not asked about.
	/// </summary>
	[Fact]
	public async Task AReadOnlyOperation_IsNotGatedAsAWrite()
	{
		await using RestConfContractHarness harness = Harness(static options => options.ReadOnlyOperations.Add("ex:ping"));
		harness.Sinks.GateVerdict = RecordingVerdict.Deny;

		RestConfResponse response = await InvokeAsync(harness, new() { Path = "ex:ping", AccessHint = DeviceOperationAccess.Read });
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => InvokeAsync(harness, new() { Path = "ex:ping" }));

		Assert.Equal(200, response.StatusCode);
		_ = Assert.Single(harness.Server.Received);
	}

	/// <summary>
	/// Verifies that a denied invocation and a dry run send nothing.
	/// </summary>
	[Fact]
	public async Task ADeniedInvocationAndADryRun_SendNothing()
	{
		await using RestConfContractHarness harness = Harness();

		RestConfResponse planned = await InvokeAsync(harness, new() { Path = "ex:ping", Body = _input, DryRun = true });
		harness.Sinks.PolicyVerdict = RecordingVerdict.Deny;
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => InvokeAsync(harness, new() { Path = "ex:ping" }));

		Assert.StartsWith("POST /operations/ex:ping", planned.PlannedText, StringComparison.Ordinal);
		Assert.Equal(0, harness.Server.ConnectionsOpened);
	}
}
