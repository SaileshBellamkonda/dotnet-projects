// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Protocol.RestConf.Loopback;

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// Tests of the writes of <see cref="IRestConfClient"/> (RFC 8040 sections 4.4 to 4.7) over the loopback server, through the runner that a host registers.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RestConfClientWriteTests
{
	private const string HOST = "device.invalid";

	private const string LIST = "ex:interfaces";

	private const string ETH0 = LIST + "/interface=eth0";

	private const string ETH1 = LIST + "/interface=eth1";

	private const string JSON = "application/yang-data+json";

	private const string XML = "application/yang-data+xml";

	private static RestConfContractHarness Harness()
	{
		RestConfContractHarness harness = new();
		harness.Server.Data.DefineList("interface", "name");
		harness.Server.Data.Seed("""{"ex:interfaces":{"interface":[{"name":"eth0","mtu":1500}]}}""");
		return harness;
	}

	private static RestConfPayload Json(string name, int mtu = 9000) =>
		new() { Encoding = RestConfEncoding.Json, Content = $$"""{"ex:interface":[{"name":"{{name}}","mtu":{{mtu}}}]}""" };

	private static Task<RestConfResponse> SendAsync(RestConfContractHarness harness, string method, RestConfRequest request, CancellationToken? cancellationToken = null)
	{
		DeviceTarget target = harness.Target(HOST);
		CancellationToken token = cancellationToken ?? TestContext.Current.CancellationToken;
		return method switch
		{
			"PUT" => harness.Client.PutAsync(target, request, token),
			"PATCH" => harness.Client.PatchAsync(target, request, token),
			"POST" => harness.Client.PostAsync(target, request, token),
			_ => harness.Client.DeleteAsync(target, request, token),
		};
	}

	// A request that each method takes and the seeded data accepts.
	private static RestConfRequest Request(string method) => method switch
	{
		"PUT" => new() { Path = ETH0, Body = Json("eth0") },
		"PATCH" => new() { Path = ETH0, Body = Json("eth0") },
		"POST" => new() { Path = LIST, Body = Json("eth1") },
		_ => new() { Path = ETH0 },
	};

	/// <summary>
	/// Verifies each write and its answer: a PUT creates or replaces, a PATCH merges, a POST creates a child and says where, a DELETE removes.
	/// </summary>
	/// <param name="method">The method.</param>
	/// <param name="path">The target.</param>
	/// <param name="status">The status of the answer.</param>
	/// <param name="location">Whether the answer names the new resource.</param>
	[Theory]
	[InlineData("PUT", ETH1, 201, false)]
	[InlineData("PUT", ETH0, 204, false)]
	[InlineData("PATCH", ETH0, 204, false)]
	[InlineData("POST", LIST, 201, true)]
	[InlineData("DELETE", ETH0, 204, false)]
	public async Task AWrite_IsSentOnce_AndItsAnswerReturned(string method, string path, int status, bool location)
	{
		await using RestConfContractHarness harness = Harness();
		RestConfRequest request = Request(method) with { Path = path };
		if (method == "PUT" && path == ETH1)
		{
			request = request with { Body = Json("eth1") };
		}

		RestConfResponse response = await SendAsync(harness, method, request);

		Assert.Equal((status, true), (response.StatusCode, response.Found));
		Assert.Null(response.Payload);
		Assert.Equal(location, response.Location?.Contains("interface=eth1", StringComparison.Ordinal) == true);
		RestConfReceived received = Assert.Single(harness.Server.Received);
		Assert.Equal(method, received.Method);
		Assert.Equal($"https://{HOST}/restconf/data/{path}", received.Address.AbsoluteUri);
		Assert.Equal(method == "DELETE" ? null : JSON, received.ContentType);
		Assert.Equal(request.Body?.Content ?? string.Empty, received.Body);
	}

	/// <summary>
	/// Verifies that the encoding of the body names both the content type and the encoding that is asked for first.
	/// </summary>
	[Fact]
	public async Task AnXmlBody_IsSentAsXml()
	{
		await using RestConfContractHarness harness = Harness();

		_ = await SendAsync(harness, "PUT", new() { Path = ETH0, Body = new() { Encoding = RestConfEncoding.Xml, Content = """<interface xmlns="urn:loopback:ex"><name>eth0</name></interface>""" } });

		RestConfReceived received = Assert.Single(harness.Server.Received);
		Assert.Equal(XML, received.ContentType);
		Assert.StartsWith(XML, received.Accept, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the preconditions of the request are sent and that a stale one refuses the write.
	/// </summary>
	/// <param name="byTag">Whether the precondition is the entity tag, or else the time.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task AStalePrecondition_FailsTheWrite(bool byTag)
	{
		await using RestConfContractHarness harness = Harness();
		RestConfRequest request = Request("PATCH") with
		{
			IfMatch = byTag ? "\"stale\"" : null,
			IfUnmodifiedSince = byTag ? null : new DateTimeOffset(2000, 1, 1, 0, 0, 0, TimeSpan.Zero),
		};

		_ = await Assert.ThrowsAsync<DeviceConfigException>(() => SendAsync(harness, "PATCH", request));

		RestConfReceived received = Assert.Single(harness.Server.Received);
		Assert.Equal(request.IfMatch, received.IfMatch);
		Assert.Equal(request.IfUnmodifiedSince, received.IfUnmodifiedSince);
	}

	/// <summary>
	/// Verifies that a POST of a child that exists fails.
	/// </summary>
	[Fact]
	public async Task APost_OfAnExistingChild_Fails()
	{
		await using RestConfContractHarness harness = Harness();

		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(() => SendAsync(harness, "POST", new() { Path = LIST, Body = Json("eth0") }));

		Assert.Equal("The device answered the POST with status 409.", failure.Message);
	}

	/// <summary>
	/// Verifies that a refused write is not sent a second time.
	/// </summary>
	/// <param name="method">The method.</param>
	[Theory]
	[InlineData("PUT")]
	[InlineData("POST")]
	[InlineData("DELETE")]
	public async Task AFailedWrite_IsNotRepeated(string method)
	{
		await using RestConfContractHarness harness = Harness();
		harness.Server.Faults.Add(RestConfFault.Status(503));

		_ = await Assert.ThrowsAsync<DeviceProtocolException>(() => SendAsync(harness, method, Request(method)));

		_ = Assert.Single(harness.Server.Received);
	}

	/// <summary>
	/// Verifies that a connection that fails after the request left makes the state of the device unknown, and that one that was never made leaves it untouched.
	/// </summary>
	/// <param name="cut">Whether the answer is cut after its headers, or else no connection is made.</param>
	/// <param name="impact">The impact that is expected.</param>
	[Theory]
	[InlineData(true, DeviceStateImpact.Unknown)]
	[InlineData(false, DeviceStateImpact.None)]
	public async Task ALostConnection_SaysWhetherTheDeviceMayHaveChanged(bool cut, DeviceStateImpact impact)
	{
		await using RestConfContractHarness harness = Harness();
		harness.Server.Faults.Add(cut ? RestConfFault.CutBody : RestConfFault.ConnectionFailure);

		DeviceConnectionException failure = await Assert.ThrowsAsync<DeviceConnectionException>(() => SendAsync(harness, "PATCH", Request("PATCH")));

		Assert.Equal(impact, failure.DeviceStateImpact);
	}

	/// <summary>
	/// Verifies that a write that the policy denies, and a dry run, send nothing.
	/// </summary>
	/// <param name="method">The method.</param>
	[Theory]
	[InlineData("PUT")]
	[InlineData("PATCH")]
	[InlineData("POST")]
	[InlineData("DELETE")]
	public async Task ADeniedWriteAndADryRun_SendNothing(string method)
	{
		await using RestConfContractHarness harness = Harness();

		RestConfResponse planned = await SendAsync(harness, method, Request(method) with { DryRun = true });
		harness.Sinks.PolicyVerdict = RecordingVerdict.Deny;
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => SendAsync(harness, method, Request(method)));

		Assert.Equal(0, planned.StatusCode);
		Assert.StartsWith(method, planned.PlannedText, StringComparison.Ordinal);
		Assert.Equal(0, harness.Server.ConnectionsOpened);
		Assert.Equal(0L, harness.Server.BytesReceived);
	}

	/// <summary>
	/// Verifies that a request that contradicts itself or lacks what its method needs is refused before anything is connected, without its values.
	/// </summary>
	/// <param name="what">What is wrong.</param>
	[Theory]
	[InlineData("no body")]
	[InlineData("other encoding")]
	[InlineData("malformed body")]
	[InlineData("weak tag")]
	[InlineData("control character in tag")]
	public async Task ARequestThatIsWrong_IsRefusedBeforeItIsSent(string what)
	{
		await using RestConfContractHarness harness = Harness();
		RestConfRequest request = Request("PUT");
		request = what switch
		{
			"no body" => request with { Body = null },
			"other encoding" => request with { Encoding = RestConfEncoding.Xml },
			"malformed body" => request with { Body = new() { Encoding = RestConfEncoding.Json, Content = "{canary" } },
			"weak tag" => request with { IfMatch = "W/\"canary\"" },
			_ => request with { IfMatch = "\"canary\"\r\nX: 1" },
		};

		ArgumentException refusal = await Assert.ThrowsAsync<ArgumentException>(() => SendAsync(harness, "PUT", request));

		Assert.DoesNotContain("canary", refusal.Message, StringComparison.Ordinal);
		Assert.Equal(0, harness.Server.ConnectionsOpened);
	}
}
