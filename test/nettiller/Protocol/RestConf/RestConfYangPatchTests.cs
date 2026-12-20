// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Protocol.RestConf.Loopback;

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// Tests of <see cref="IRestConfClient.PatchEditsAsync"/> (RFC 8072) over the loopback server and of the reading of the status of a patch.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RestConfYangPatchTests
{
	private const string HOST = "device.invalid";

	private const string LIST = "ex:interfaces";

	private const string XMLNS = "urn:ietf:params:xml:ns:yang:ietf-yang-patch";

	private static RestConfContractHarness Harness()
	{
		RestConfContractHarness harness = new();
		harness.Server.Data.DefineList("interface", "name");
		harness.Server.Data.Seed("""{"ex:interfaces":{"interface":[{"name":"eth0","mtu":1500}]}}""");
		return harness;
	}

	private static RestConfPayload Json(string name, int mtu) =>
		new() { Encoding = RestConfEncoding.Json, Content = $$"""{"ex:interface":[{"name":"{{name}}","mtu":{{mtu}}}]}""" };

	private static RestConfEdit Edit(string id, RestConfEditOperation operation, string name, RestConfPayload? value = null) =>
		new() { EditId = id, Operation = operation, Target = $"/interface={name}", Value = value };

	private static Task<RestConfResponse> PatchAsync(RestConfContractHarness harness, RestConfRequest request) =>
		harness.Client.PatchEditsAsync(harness.Target(HOST), request, TestContext.Current.CancellationToken);

	private static async Task<string> ReadAsync(RestConfContractHarness harness) =>
		(await harness.Client.GetAsync(harness.Target(HOST), new() { Path = LIST }, TestContext.Current.CancellationToken)).Payload!.Content;

	/// <summary>
	/// Verifies that three edits are sent as one patch, applied in the order given and reported as done.
	/// </summary>
	[Fact]
	public async Task ThreeEdits_ApplyInOrder()
	{
		await using RestConfContractHarness harness = Harness();

		RestConfResponse response = await PatchAsync(harness, new()
		{
			Path = LIST,
			Comment = "add eth1",
			Edits =
			[
				Edit("a", RestConfEditOperation.Create, "eth1", Json("eth1", 1)),
				Edit("b", RestConfEditOperation.Merge, "eth1", Json("eth1", 2)),
				Edit("c", RestConfEditOperation.Delete, "eth0"),
			],
		});

		Assert.Equal((200, true), (response.StatusCode, response.Found));
		Assert.Empty(response.EditStatuses);
		RestConfReceived received = Assert.Single(harness.Server.Received);
		Assert.Equal(("PATCH", "application/yang-patch+json"), (received.Method, received.ContentType));
		Assert.StartsWith("""{"ietf-yang-patch:yang-patch":{"patch-id":"patch","comment":"add eth1","edit":[{"edit-id":"a","operation":"create","target":"/interface=eth1","value":{"ex:interface":""", received.Body, StringComparison.Ordinal);
		Assert.Contains("\"mtu\":2", await ReadAsync(harness), StringComparison.Ordinal);
		Assert.DoesNotContain("eth0", await ReadAsync(harness), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a patch in XML is sent and its status read in XML, with the identifier and the position of the request.
	/// </summary>
	[Fact]
	public async Task AnXmlPatch_IsSentAndItsStatusRead()
	{
		await using RestConfContractHarness harness = Harness();
		RestConfPayload value = new() { Encoding = RestConfEncoding.Xml, Content = """<interface xmlns="urn:loopback:ex"><name>eth1</name></interface>""" };

		RestConfResponse response = await PatchAsync(harness, new()
		{
			Path = LIST,
			PatchId = "p7",
			Edits = [Edit("a", RestConfEditOperation.Insert, "eth1", value) with { Where = RestConfInsertPosition.After, Point = "/interface=eth0" }],
		});

		Assert.Equal(200, response.StatusCode);
		RestConfReceived received = Assert.Single(harness.Server.Received);
		Assert.Equal("application/yang-patch+xml", received.ContentType);
		Assert.StartsWith($"<yang-patch xmlns=\"{XMLNS}\"><patch-id>p7</patch-id><edit><edit-id>a</edit-id><operation>insert</operation><target>/interface=eth1</target><point>/interface=eth0</point><where>after</where><value><interface", received.Body, StringComparison.Ordinal);
		Assert.Contains("eth1", await ReadAsync(harness), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a failing edit fails the call, is named with its error tag, and that nothing was applied.
	/// </summary>
	[Fact]
	public async Task AFailingEdit_IsNamed_AndNothingIsApplied()
	{
		await using RestConfContractHarness harness = Harness();

		RestConfPatchException failure = await Assert.ThrowsAsync<RestConfPatchException>(() => PatchAsync(harness, new()
		{
			Path = LIST,
			Edits = [Edit("first", RestConfEditOperation.Delete, "eth0"), Edit("second", RestConfEditOperation.Delete, "eth9")],
		}));

		Assert.Equal("The device refused the YANG Patch: second (data-missing).", failure.Message);
		RestConfEditStatus status = Assert.Single(failure.EditStatuses);
		Assert.Equal(("second", false), (status.EditId, status.Succeeded));
		Assert.Equal(["data-missing"], status.ErrorTags);
		Assert.Equal(DeviceStateImpact.None, failure.DeviceStateImpact);
		Assert.Contains("eth0", await ReadAsync(harness), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that an answer that is an error without a status fails by its HTTP status.
	/// </summary>
	/// <param name="status">The status.</param>
	/// <param name="failure">The type of the failure.</param>
	[Theory]
	[InlineData(409, typeof(DeviceConfigException))]
	[InlineData(500, typeof(DeviceProtocolException))]
	public async Task AnErrorWithoutAStatusDocument_FailsByItsStatus(int status, Type failure)
	{
		await using RestConfContractHarness harness = Harness();
		harness.Server.Faults.Add(RestConfFault.Status(status));

		Exception thrown = await Assert.ThrowsAnyAsync<Exception>(() => PatchAsync(harness, new() { Path = LIST, Edits = [Edit("a", RestConfEditOperation.Delete, "eth0")] }));

		Assert.IsType(failure, thrown);
		_ = Assert.Single(harness.Server.Received);
	}

	/// <summary>
	/// Verifies that a 2xx answer is a success although its status cannot be read: the patch was applied.
	/// </summary>
	/// <param name="status">The status.</param>
	/// <param name="malformed">Whether the body is malformed, or else another document.</param>
	[Theory]
	[InlineData(200, true)]
	[InlineData(204, false)]
	public async Task ASuccessWithoutAReadableStatus_IsNoFailure(int status, bool malformed)
	{
		await using RestConfContractHarness harness = Harness();
		harness.Server.Faults.Add(malformed ? RestConfFault.MalformedBody : RestConfFault.WrongStatus(status));

		RestConfResponse response = await PatchAsync(harness, new() { Path = LIST, Edits = [Edit("a", RestConfEditOperation.Delete, "eth0")] });

		Assert.Equal((status, true), (response.StatusCode, response.Found));
		Assert.Empty(response.EditStatuses);
	}

	/// <summary>
	/// Verifies that a patch that is not well-formed is refused before anything is connected.
	/// </summary>
	/// <param name="what">What is wrong.</param>
	[Theory]
	[InlineData("no edits")]
	[InlineData("duplicate id")]
	[InlineData("blank id")]
	[InlineData("undefined operation")]
	[InlineData("create without value")]
	[InlineData("delete with value")]
	[InlineData("where on merge")]
	[InlineData("point without where")]
	[InlineData("point with first")]
	[InlineData("before without point")]
	[InlineData("point that is no path")]
	[InlineData("two encodings")]
	[InlineData("malformed value")]
	[InlineData("control character in comment")]
	[InlineData("line break in id")]
	[InlineData("tab in id")]
	[InlineData("line separator in id")]
	public async Task APatchThatIsWrong_IsRefusedBeforeItIsSent(string what)
	{
		await using RestConfContractHarness harness = Harness();
		RestConfEdit create = Edit("a", RestConfEditOperation.Create, "eth1", Json("eth1", 1));
		RestConfEdit insert = create with { Operation = RestConfEditOperation.Insert };
		RestConfEdit[] edits = what switch
		{
			"no edits" => [],
			"duplicate id" => [create, Edit("a", RestConfEditOperation.Delete, "eth0")],
			"blank id" => [create with { EditId = " " }],
			"line break in id" => [create with { EditId = "canary\r\nedit b" }],
			"tab in id" => [create with { EditId = "canary\t" }],
			"line separator in id" => [create with { EditId = "canary\u2028" }],
			"undefined operation" => [create with { Operation = (RestConfEditOperation)99 }],
			"create without value" => [create with { Value = null }],
			"delete with value" => [create with { Operation = RestConfEditOperation.Delete }],
			"where on merge" => [create with { Operation = RestConfEditOperation.Merge, Where = RestConfInsertPosition.First }],
			"point without where" => [insert with { Point = "/interface=eth0" }],
			"point with first" => [insert with { Where = RestConfInsertPosition.First, Point = "/interface=eth0" }],
			"before without point" => [insert with { Where = RestConfInsertPosition.Before }],
			"point that is no path" => [insert with { Where = RestConfInsertPosition.Before, Point = "canary" }],
			"two encodings" => [create, Edit("b", RestConfEditOperation.Create, "eth2", new() { Encoding = RestConfEncoding.Xml, Content = "<interface xmlns=\"urn:x\"/>" })],
			"malformed value" => [create with { Value = new() { Encoding = RestConfEncoding.Json, Content = "{canary" } }],
			_ => [create],
		};

		ArgumentException refusal = await Assert.ThrowsAnyAsync<ArgumentException>(() => PatchAsync(harness, new() { Path = LIST, Edits = edits, Comment = what == "control character in comment" ? "canary\u0001" : null }));

		Assert.DoesNotContain("canary", refusal.Message, StringComparison.Ordinal);
		Assert.Equal(0, harness.Server.ConnectionsOpened);
	}

	/// <summary>
	/// Verifies that a dry run plans the edits and sends nothing.
	/// </summary>
	[Fact]
	public async Task ADryRun_PlansAndSendsNothing()
	{
		await using RestConfContractHarness harness = Harness();

		RestConfResponse response = await PatchAsync(harness, new() { Path = LIST, DryRun = true, Edits = [Edit("a", RestConfEditOperation.Delete, "eth0")] });

		Assert.Contains("edit a: delete /interface=eth0", response.PlannedText, StringComparison.Ordinal);
		Assert.Equal(0, harness.Server.ConnectionsOpened);
	}

	private static RestConfPatchStatus? Parse(string content, RestConfEncoding encoding = RestConfEncoding.Json) =>
		RestConfYangPatch.ParseStatus(new() { Encoding = encoding, Content = content }, ["a", "b"]);

	/// <summary>
	/// Verifies the status of success under both names of its root, in both encodings.
	/// </summary>
	[Fact]
	public void ASuccessStatus_IsReadUnderEitherName()
	{
		Assert.True(Parse("""{"ietf-yang-patch:yang-patch-status":{"patch-id":"p","ok":[null]}}""")!.Ok);
		Assert.True(Parse("""{"ietf-restconf:yang-patch-status":{"patch-id":"p","ok":[null]}}""")!.Ok);
		Assert.True(Parse($"<yang-patch-status xmlns=\"{XMLNS}\"><patch-id>p</patch-id><ok/></yang-patch-status>", RestConfEncoding.Xml)!.Ok);
	}

	/// <summary>
	/// Verifies that global errors and the errors of edits are read, that only identifiers of the request and tags of the form of RFC 8040 are taken, and that nothing else of the device is kept.
	/// </summary>
	[Fact]
	public void Errors_AreReadAndBounded()
	{
		RestConfPatchStatus global = Parse("""{"ietf-yang-patch:yang-patch-status":{"patch-id":"p","global-errors":{"error":[{"error-type":"protocol","error-tag":"in-use","error-message":"secret"}]}}}""")!;
		RestConfPatchStatus edits = Parse(
			$"<yang-patch-status xmlns=\"{XMLNS}\"><patch-id>p</patch-id><edit-status><edit><edit-id>a</edit-id><ok/></edit><edit><edit-id>b</edit-id><errors><error><error-tag>Not A Tag secret</error-tag></error></errors></edit><edit><edit-id>secret</edit-id><ok/></edit></edit-status></yang-patch-status>",
			RestConfEncoding.Xml)!;

		Assert.False(global.Ok);
		Assert.Equal(["in-use"], global.GlobalTags);
		Assert.False(edits.Ok);
		Assert.Equal(["a", "b"], edits.Edits.Select(static edit => edit.EditId));
		Assert.Equal([true, false], edits.Edits.Select(static edit => edit.Succeeded));
		Assert.Equal(["unknown"], edits.Edits[1].ErrorTags);
	}

	/// <summary>
	/// Verifies that a document that is not a status, or that says neither <c>ok</c> nor errors, is not one.
	/// </summary>
	/// <param name="content">The body.</param>
	[Theory]
	[InlineData("""{"ietf-restconf:errors":{"error":[{"error-tag":"in-use"}]}}""")]
	[InlineData("""{"ietf-yang-patch:yang-patch-status":{"patch-id":"p"}}""")]
	[InlineData("""{"ietf-yang-patch:yang-patch-status":[1]}""")]
	public void ADocumentWithoutAnOutcome_IsNotAStatus(string content) => Assert.Null(Parse(content));
	/// <summary>
	/// Verifies that no more edit statuses are read than the request has edits.
	/// </summary>
	[Fact]
	public void EditStatuses_AreReadUpToTheNumberOfEdits()
	{
		string entries = string.Join(',', Enumerable.Repeat("""{"edit-id":"a","errors":{"error":[{"error-tag":"in-use"}]}}""", 500));

		RestConfPatchStatus status = Parse($$$$"""{"ietf-yang-patch:yang-patch-status":{"patch-id":"p","edit-status":{"edit":[{{{{entries}}}}]}}}""")!;
		RestConfPatchStatus xml = Parse(
			$"<yang-patch-status xmlns=\"{XMLNS}\"><edit-status>{string.Concat(Enumerable.Repeat("<edit><edit-id>a</edit-id><ok/></edit>", 500))}</edit-status><ok/></yang-patch-status>",
			RestConfEncoding.Xml)!;

		Assert.Equal(2, status.Edits.Count);
		Assert.Equal(2, xml.Edits.Count);
	}

	/// <summary>
	/// Verifies that the body of a patch has a size limit of its own, over all its values.
	/// </summary>
	/// <param name="encoding">The encoding.</param>
	[Theory]
	[InlineData(RestConfEncoding.Json)]
	[InlineData(RestConfEncoding.Xml)]
	public void ABuiltPatch_IsBounded(RestConfEncoding encoding)
	{
		RestConfPayload value = new()
		{
			Encoding = encoding,
			Content = encoding == RestConfEncoding.Json ? $$"""{"ex:a":"{{new string('x', 600)}}"}""" : $"<a xmlns=\"urn:x\">{new string('x', 600)}</a>",
		};
		RestConfEdit[] edits = [Edit("a", RestConfEditOperation.Create, "a", value), Edit("b", RestConfEditOperation.Create, "b", value)];

		_ = RestConfYangPatch.Build("p", comment: null, encoding, LIST, edits, maxBytes: 2000);
		ArgumentException refusal = Assert.Throws<ArgumentException>(() => RestConfYangPatch.Build("p", comment: null, encoding, LIST, edits, maxBytes: 1200));

		Assert.Equal("The body of the YANG Patch is larger than the limit of a payload.", refusal.Message);
	}
}
