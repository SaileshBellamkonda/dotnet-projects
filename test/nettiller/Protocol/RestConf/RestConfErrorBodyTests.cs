// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Text;

using GoldBull.NetTiller.Protocol.RestConf.Loopback;

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// Tests of what is taken from the <c>errors</c> body of an answer (RFC 8040 section 7.1).
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RestConfErrorBodyTests
{
	private const string HOST = "device.invalid";

	private const string LIST = "ex:interfaces";

	private const string JSON = "application/yang-data+json";

	private const string XML = "application/yang-data+xml";

	private const string BARE = "application/yang-data";

	// The password of the harness, and the form in which basic authentication sends it.
	private const string PASSWORD = "restconf-canary-password";

	private const string LEAF = "leaf-canary-value";

	private const string ONE_XML = """
		<errors xmlns="urn:ietf:params:xml:ns:yang:ietf-restconf"><error><error-type>application</error-type><error-tag>data-exists</error-tag>
		<error-app-tag>app-1</error-app-tag><error-path>/ex:interfaces/interface[name='eth0']</error-path><error-message>canary text</error-message></error></errors>
		""";

	private static readonly string _one = Errors(("data-exists", "/ex:interfaces/interface[name='eth0']", "canary text"));

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	private static string Errors(params (string Tag, string? Path, string? Message)[] errors) => new System.Text.Json.Nodes.JsonObject
	{
		["ietf-restconf:errors"] = new System.Text.Json.Nodes.JsonObject
		{
			["error"] = new System.Text.Json.Nodes.JsonArray([.. errors.Select(static error => new System.Text.Json.Nodes.JsonObject
			{
				["error-type"] = "application",
				["error-tag"] = error.Tag,
				["error-app-tag"] = "app-1",
				["error-path"] = error.Path,
				["error-message"] = error.Message,
			})]),
		},
	}.ToJsonString();

	private static RestConfMessage Answer(int status, string contentType, string body) => new()
	{
		StatusCode = status,
		Headers = RestConfMessage.HeadersOf(("Content-Type", contentType)),
		Body = Encoding.UTF8.GetBytes(body),
	};

	private static IReadOnlyList<RestConfError> Parse(string contentType, string body) => RestConfErrorBody.Parse(Answer(409, contentType, body), static text => text);

	private static NetTillerException Map(int status, string body) => RestConfErrorMapper.Map(Answer(status, JSON, body), "PUT", static text => text);

	private static RestConfContractHarness Harness()
	{
		RestConfContractHarness harness = new();
		harness.Server.Data.DefineList("interface", "name");
		harness.Server.Data.Seed("""{"ex:interfaces":{"interface":[{"name":"eth0","mtu":1500}]}}""");
		return harness;
	}

	private static RestConfPayload Body(RestConfEncoding encoding, string content) => new() { Encoding = encoding, Content = content };

	/// <summary>
	/// Verifies that each member of an error is read, in both encodings.
	/// </summary>
	/// <param name="xml">Whether the body is XML.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task AnErrorsBody_IsKeptOnTheFailure(bool xml)
	{
		await using RestConfContractHarness harness = Harness();
		harness.Server.Faults.Add(RestConfFault.ErrorBody(409, xml ? ONE_XML : _one, xml ? XML : JSON));

		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(
			() => harness.Client.DeleteAsync(harness.Target(HOST), new() { Path = LIST + "/interface=eth0" }, Token));

		RestConfError error = Assert.Single(failure.GetRestConfErrors());
		Assert.Equal(
			new RestConfError { Type = "application", Tag = "data-exists", AppTag = "app-1", Path = "/ex:interfaces/interface[name='eth0']", Message = "canary text" }, error);
		Assert.Equal("The device answered the DELETE with status 409 (data-exists at /ex:interfaces/interface).", failure.Message);
		Assert.Equal("RestConfError { Tag = data-exists }", error.ToString());
	}

	/// <summary>
	/// Verifies that the media type without a suffix is read by what the body begins with.
	/// </summary>
	/// <param name="xml">Whether the body is XML.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void ABodyOfTheBareMediaType_IsReadByItsFirstCharacter(bool xml) =>
		Assert.Equal("data-exists", Assert.Single(Parse(BARE + "; charset=utf-8", "  \r\n" + (xml ? ONE_XML : _one))).Tag);

	/// <summary>
	/// Verifies that an error that a server writes without its array is read; Clixon writes one error so.
	/// </summary>
	[Fact]
	public void AnErrorThatIsNotInAnArray_IsRead() =>
		Assert.Equal("unknown-element", Assert.Single(Parse(JSON, """{"ietf-restconf:errors":{"error":{"error-tag":"unknown-element"}}}""")).Tag);

	/// <summary>
	/// Verifies that anything that is no errors document gives no error and no exception.
	/// </summary>
	/// <param name="contentType">The content type.</param>
	/// <param name="body">The body.</param>
	[Theory]
	[InlineData("text/html", """{"ietf-restconf:errors":{"error":[{"error-tag":"in-use"}]}}""")]
	[InlineData("application/json", """{"ietf-restconf:errors":{"error":[{"error-tag":"in-use"}]}}""")]
	[InlineData(JSON, "{\"ietf-restconf:errors\":")]
	[InlineData(JSON, """{"ietf-restconf:errors":"in-use"}""")]
	[InlineData(JSON, """{"ietf-restconf:errors":{"error":["in-use",1,null]}}""")]
	[InlineData(JSON, """{"ietf-restconf:errors":{"error":"in-use"}}""")]
	[InlineData(JSON, """[1]""")]
	[InlineData(XML, "<!DOCTYPE errors [<!ENTITY a \"b\">]><errors><error><error-tag>&a;</error-tag></error></errors>")]
	[InlineData(XML, "<other><error><error-tag>in-use</error-tag></error></other>")]
	[InlineData(BARE, "in-use")]
	[InlineData(BARE, "")]
	public void ABodyThatIsNoErrorsDocument_GivesNoError(string contentType, string body) => Assert.Empty(Parse(contentType, body));

	/// <summary>
	/// Verifies that the number of errors and the length of their texts are bounded, and that control characters are taken out.
	/// </summary>
	[Fact]
	public void TheErrorsAndTheirTexts_AreBounded()
	{
		string body = Errors([.. Enumerable.Repeat(("in-use", (string?)("/" + new string('p', 5000)), (string?)("line\r\nline" + new string('m', 5000))), 50)]);

		IReadOnlyList<RestConfError> errors = Parse(JSON, body);

		Assert.Equal(8, errors.Count);
		Assert.Equal((512, 512), (errors[0].Path!.Length, errors[0].Message!.Length));
		Assert.StartsWith("line  line", errors[0].Message, StringComparison.Ordinal);
		Assert.True(Map(409, body).Message.Length < 4000);
	}

	/// <summary>
	/// Verifies that a text over the cap is dropped without being masked, and that one under it is kept, cut.
	/// </summary>
	[Fact]
	public void AnOverLongText_IsDropped_AndNeverMasked()
	{
		int masked = 0;
		string body = Errors(("in-use", "/" + new string('p', 70_000), new string('m', 70_000)), ("in-use", "/ex:a", new string('m', 60_000)));

		IReadOnlyList<RestConfError> errors = RestConfErrorBody.Parse(Answer(409, JSON, body), text =>
		{
			masked++;
			return text;
		});

		Assert.Equal([(null, null), ("/ex:a", new string('m', 512))], errors.Select(static error => (error.Path, error.Message)));

		// The two app tags and the path and message that fit.
		Assert.Equal(4, masked);
	}

	/// <summary>
	/// Verifies that a request whose every value counts as a secret, and a large message of the device, end quickly with the texts of the device dropped.
	/// </summary>
	[Fact]
	public async Task ALargeWithheldBody_AndALargeMessage_EndQuicklyWithNoMessage()
	{
		await using RestConfContractHarness harness = Harness();

		// Over the limit of the payload redactor, which withholds it: every value of it is then a secret.
		string content = "{\"ietf-interfaces:interfaces\":{\"list\":[" + string.Join(',', Enumerable.Range(0, 5000).Select(static index => $"\"{index:D5}{new string('v', 295)}\"")) + "]}}";
		harness.Server.Faults.Add(RestConfFault.ErrorBody(400, Errors(("invalid-value", "/ex:a", new string('m', 200_000)))));
		Stopwatch clock = Stopwatch.StartNew();

		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(() => harness.Client.PutAsync(harness.Target(HOST), new() { Path = LIST, Body = Body(RestConfEncoding.Json, content) }, Token));

		RestConfError error = Assert.Single(failure.GetRestConfErrors());
		Assert.Equal(("invalid-value", null), (error.Tag, error.Message));
		Assert.True(clock.Elapsed < TimeSpan.FromSeconds(10), $"The failure took {clock.Elapsed}.");
	}

	/// <summary>
	/// Verifies that a tag and a type that the specification does not have are not repeated.
	/// </summary>
	[Fact]
	public void AnUnknownTagOrType_IsNotRepeated()
	{
		const string BODY = """{"ietf-restconf:errors":{"error":[{"error-type":"canary-type","error-tag":"canary-tag"}]}}""";

		RestConfError error = Assert.Single(Parse(JSON, BODY));

		Assert.Equal((null, "unknown"), (error.Type, error.Tag));
		Assert.DoesNotContain("canary", Map(409, BODY).Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the message holds the path without its key values, and no text that is not a path.
	/// </summary>
	/// <param name="path">The path that the device sends.</param>
	/// <param name="shown">The part of the message after the tag.</param>
	[Theory]
	[InlineData("/ex:a/b[k='canary]\"'][n=\"2\"]/ex:c", " at /ex:a/b/ex:c")]
	[InlineData("/ex:a/b[.='canary']", " at /ex:a/b")]
	[InlineData("/ex:a/canary text", "")]
	[InlineData("canary", "")]
	[InlineData("/ex:a/b[k='canary", "")]
	public void TheMessage_HoldsAPathWithoutValuesOrNoPath(string path, string shown) =>
		Assert.Equal($"The device answered the PUT with status 409 (data-exists{shown}).", Map(409, Errors(("data-exists", path, "canary"))).Message);

	/// <summary>
	/// Verifies that several errors in one answer give the kind that leaves the caller the least to hope from a retry.
	/// </summary>
	/// <param name="status">The status.</param>
	/// <param name="first">The first tag.</param>
	/// <param name="second">The second tag.</param>
	/// <param name="type">The type of the failure.</param>
	[Theory]
	[InlineData(409, "in-use", "lock-denied", typeof(DeviceBusyException))]
	[InlineData(409, "in-use", "data-exists", typeof(DeviceConfigException))]
	[InlineData(400, "invalid-value", "too-big", typeof(DeviceOutputLimitExceededException))]
	public void SeveralErrors_GiveTheMostSevereKind(int status, string first, string second, Type type) =>
		Assert.IsType(type, Map(status, Errors((first, null, null), (second, null, null))));

	/// <summary>
	/// Verifies that a secret of the call that the device echoes, a credential or a secret leaf of the request, is masked in what is kept and shows in no message.
	/// </summary>
	/// <param name="call">The call.</param>
	[Theory]
	[InlineData("PUT json")]
	[InlineData("PUT xml")]
	[InlineData("edits")]
	[InlineData("invoke")]
	public async Task AnEchoedSecret_IsMaskedAndBounded(string call)
	{
		await using RestConfContractHarness harness = Harness();
		string basic = Convert.ToBase64String(Encoding.UTF8.GetBytes($"netops:{PASSWORD}"));
		string echo = $"refused {PASSWORD} {basic} {LEAF} {new string('x', 5000)}";
		harness.Server.Faults.Add(RestConfFault.ErrorBody(400, Errors(("invalid-value", $"/ex:a/{PASSWORD}[k='{LEAF}']", echo))));
		RestConfClient client = harness.Client;
		DeviceTarget target = harness.Target(HOST);
		RestConfPayload entry = Body(RestConfEncoding.Json, $$"""{"ex:interface":[{"name":"eth0","ex:password":"{{LEAF}}"}]}""");

		NetTillerException failure = await Assert.ThrowsAnyAsync<NetTillerException>(() => call switch
		{
			"PUT json" => client.PutAsync(target, new() { Path = LIST + "/interface=eth0", Body = entry }, Token),
			"PUT xml" => client.PutAsync(
				target,
				new() { Path = LIST + "/interface=eth0", Body = Body(RestConfEncoding.Xml, $"<interface xmlns=\"urn:ex\"><name>eth0</name><password>{LEAF}</password></interface>") },
				Token),
			"edits" => client.PatchEditsAsync(
				target, new() { Path = LIST, Edits = [new() { EditId = "a", Operation = RestConfEditOperation.Merge, Target = "/interface=eth0", Value = entry }] }, Token),
			_ => client.InvokeOperationAsync(
				target, new() { Path = "example-ops:reboot", Body = Body(RestConfEncoding.Json, "{\"example-ops:input\":{\"secret\":\"" + LEAF + "\"}}") }, Token),
		});

		RestConfError error = Assert.Single(failure.GetRestConfErrors());
		foreach (string text in (string[])[error.Path!, error.Message!, failure.ToString()])
		{
			Assert.DoesNotContain(PASSWORD, text, StringComparison.Ordinal);
			Assert.DoesNotContain(basic, text, StringComparison.Ordinal);
			Assert.DoesNotContain(LEAF, text, StringComparison.Ordinal);
		}

		Assert.StartsWith("refused *** *** *** xxx", error.Message, StringComparison.Ordinal);
		Assert.Equal(512, error.Message!.Length);
	}

	/// <summary>
	/// Verifies that a credential that the device echoes to a read is masked.
	/// </summary>
	[Fact]
	public async Task AnEchoedCredential_OfARead_IsMasked()
	{
		await using RestConfContractHarness harness = Harness();
		harness.Server.Faults.Add(RestConfFault.ErrorBody(401, Errors(("access-denied", null, $"no such password: {PASSWORD}"))));

		DeviceAuthenticationException failure = await Assert.ThrowsAsync<DeviceAuthenticationException>(
			() => harness.Client.GetAsync(harness.Target(HOST), new() { Path = LIST }, Token));

		Assert.Equal("no such password: ***", Assert.Single(failure.GetRestConfErrors()).Message);
		Assert.DoesNotContain(PASSWORD, failure.ToString(), StringComparison.Ordinal);
	}
}
