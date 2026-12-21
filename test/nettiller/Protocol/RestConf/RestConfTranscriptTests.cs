// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;
using System.Text.Json.Nodes;

using GoldBull.NetTiller.Core.Operations;
using GoldBull.NetTiller.Core.Telemetry;
using GoldBull.NetTiller.Protocol.RestConf.Loopback;

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// Tests of what the client writes to the transcript of an operation: the request and the answer as one text each, their correlation, the redaction of the bodies and what is recorded of a failure. The expectations
/// come from the operation transcript of Core (what a recorder takes, what a sink keeps) and from the redaction options of the domain; the format of the text is that of <see cref="RestConfTranscriptRecorder"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RestConfTranscriptTests
{
	private const string HOST = "device.invalid";

	private const string PATH = "ex:interfaces/interface=eth0";

	private const string MASK = "********";

	private const string SEED_LEAF = "canary-seed-leaf-91c2";

	private const string REQUEST_LEAF = "canary-request-leaf-5d07";

	private const string KEY = "canary-key-7f3a";

	// The most characters of an entry that the operation transcript keeps.
	private const int ENTRY_LIMIT = 1024 * 1024;

	private const string ACCEPT_JSON = "Accept: application/yang-data+json, application/yang-data+xml;q=0.9";

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	/// <summary>
	/// Verifies that a read is recorded as a request and an answer of the operation, with one correlation, in the text that the recorder writes, and that the transcript is one of typed messages.
	/// </summary>
	[Fact]
	public async Task AGet_IsRecordedAsARequestAndItsAnswer()
	{
		await using RestConfContractHarness harness = Harness();

		_ = await harness.Client.GetAsync(harness.Target(HOST), new() { Path = PATH }, Token);

		Assert.Equal(TranscriptKind.Rpc, Assert.Single(harness.Sinks.TranscriptSessions).Kind);
		TranscriptEntry[] messages = Messages(harness);
		Assert.Equal([TranscriptDirection.Write, TranscriptDirection.Read], messages.Select(static entry => entry.Direction));
		Assert.All(messages, static entry => Assert.Equal("restconf.get", entry.Operation));
		Assert.False(string.IsNullOrEmpty(messages[0].Correlation));
		Assert.Equal(messages[0].Correlation, messages[1].Correlation);
		Assert.Equal($"GET /restconf/data/{PATH}\n{ACCEPT_JSON}", messages[0].Text);

		string answer = messages[1].Text!;
		Assert.StartsWith("HTTP 200\n", answer, StringComparison.Ordinal);
		Assert.Contains("\nContent-Type: application/yang-data+json\n", answer, StringComparison.Ordinal);
		Assert.Contains("\nETag: ", answer, StringComparison.Ordinal);
		Assert.Contains("\n\n{", answer, StringComparison.Ordinal);
		Assert.Contains("\"mtu\":1500", answer, StringComparison.Ordinal);

		// Only the closed set of headers is recorded: the answer of the server also says that it must not be cached.
		Assert.DoesNotContain("Cache-Control", answer, StringComparison.OrdinalIgnoreCase);
	}

	/// <summary>
	/// Verifies that every method of the client writes its own operation name, and that a request body follows the headers after an empty line.
	/// </summary>
	/// <param name="call">The call.</param>
	/// <param name="operation">The operation name that the entries carry.</param>
	/// <param name="start">How the text of the request starts.</param>
	[Theory]
	[InlineData("put", "restconf.put", "PUT /restconf/data/ex:interfaces/interface=eth0\n")]
	[InlineData("post", "restconf.post", "POST /restconf/data/ex:interfaces\n")]
	[InlineData("delete", "restconf.delete", "DELETE /restconf/data/ex:interfaces/interface=eth0\n")]
	[InlineData("edits", "restconf.edits", "PATCH /restconf/data/ex:interfaces\n")]
	[InlineData("invoke", "restconf.invoke", "POST /restconf/operations/example-ops:reboot\n")]
	public async Task EveryMethod_IsRecordedUnderItsOperation(string call, string operation, string start)
	{
		await using RestConfContractHarness harness = Harness();
		DeviceTarget target = harness.Target(HOST);

		_ = call switch
		{
			"put" => await harness.Client.PutAsync(target, new() { Path = PATH, Body = Json("eth0", 9000) }, Token),
			"post" => await harness.Client.PostAsync(target, new() { Path = "ex:interfaces", Body = Json("eth1", 9000) }, Token),
			"delete" => await harness.Client.DeleteAsync(target, new() { Path = PATH }, Token),
			"edits" => await harness.Client.PatchEditsAsync(target, new() { Path = "ex:interfaces", Edits = [new() { EditId = "a", Operation = RestConfEditOperation.Delete, Target = "/interface=eth0" }] }, Token),
			_ => await harness.Client.InvokeOperationAsync(target, new() { Path = "example-ops:reboot" }, Token),
		};

		TranscriptEntry[] messages = Messages(harness);
		Assert.Equal(2, messages.Length);
		Assert.All(messages, entry => Assert.Equal(operation, entry.Operation));
		Assert.StartsWith(start, messages[0].Text, StringComparison.Ordinal);
		Assert.StartsWith("HTTP 2", messages[1].Text, StringComparison.Ordinal);
		Assert.Equal(call is "put" or "post" or "edits", messages[0].Text!.Contains("\n\n", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that the leaves that the redaction of the domain names are replaced in both encodings, in the request and in the answer, and that the rest of the body is kept.
	/// </summary>
	/// <param name="encoding">The encoding of the exchange.</param>
	[Theory]
	[InlineData(RestConfEncoding.Json)]
	[InlineData(RestConfEncoding.Xml)]
	public async Task TheNamedLeaves_AreMasked_InBothEncodings(RestConfEncoding encoding)
	{
		await using RestConfContractHarness harness = Harness();
		DeviceTarget target = harness.Target(HOST);
		RestConfPayload body = encoding == RestConfEncoding.Json
			? Json("eth0", 9000, REQUEST_LEAF)
			: new() { Encoding = encoding, Content = $"""<interface xmlns="urn:loopback:ex"><name>eth0</name><mtu>9000</mtu><password>{REQUEST_LEAF}</password></interface>""" };

		_ = await harness.Client.PutAsync(target, new() { Path = PATH, Body = body }, Token);
		_ = await harness.Client.GetAsync(target, new() { Path = PATH, Encoding = encoding }, Token);

		TranscriptEntry[] messages = Messages(harness);
		Assert.Equal(4, messages.Length);
		string[] texts = [.. messages.Select(static entry => entry.Text!)];
		Assert.All(texts, static text =>
		{
			Assert.DoesNotContain(REQUEST_LEAF, text, StringComparison.Ordinal);
			Assert.DoesNotContain(SEED_LEAF, text, StringComparison.Ordinal);
		});

		// The request body and the body of the answer hold the mask where the leaf is, and the leaves that no name covers.
		Assert.Contains(MASK, texts[0], StringComparison.Ordinal);
		Assert.Contains("9000", texts[0], StringComparison.Ordinal);
		Assert.Contains(MASK, texts[3], StringComparison.Ordinal);
		Assert.Contains("9000", texts[3], StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a value of the request that the device repeats under a name that nothing redacts is masked in the answer too, and so is the password of the credentials.
	/// </summary>
	[Fact]
	public async Task WhatADeviceEchoes_IsMaskedInTheAnswer()
	{
		await using RestConfContractHarness harness = Harness();
		DeviceTarget target = harness.Target(HOST);
		harness.Server.Faults.Add(RestConfFault.ErrorBody(400, Echo($"refused {REQUEST_LEAF} for {target.Credentials!.Password}")));

		_ = await Assert.ThrowsAnyAsync<NetTillerException>(() => harness.Client.PutAsync(target, new() { Path = PATH, Body = Json("eth0", 9000, REQUEST_LEAF) }, Token));

		TranscriptEntry answer = Messages(harness)[1];
		Assert.StartsWith("HTTP 400\n", answer.Text, StringComparison.Ordinal);
		Assert.Contains("refused *** for ***", answer.Text, StringComparison.Ordinal);
		Assert.All(harness.Sinks.TranscriptEntries, entry => Assert.DoesNotContain(REQUEST_LEAF, entry.Text, StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that nothing that authenticates the call is recorded: no header of the credentials, not the form in which basic authentication sends them, not the password.
	/// </summary>
	[Fact]
	public async Task TheCredentials_ReachNoEntry()
	{
		await using RestConfContractHarness harness = Harness();
		DeviceTarget target = harness.Target(HOST);
		string basic = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{target.Credentials!.Username}:{target.Credentials.Password}"));

		_ = await harness.Client.GetAsync(target, new() { Path = PATH }, Token);

		Assert.NotNull(harness.Server.Received[^1].Authorization);
		Assert.NotEmpty(harness.Sinks.TranscriptEntries);
		foreach (string? text in harness.Sinks.TranscriptEntries.SelectMany(static entry => new[] { entry.Text, entry.Correlation, entry.Operation }))
		{
			Assert.DoesNotContain("Authorization", text, StringComparison.OrdinalIgnoreCase);
			Assert.DoesNotContain(basic, text, StringComparison.Ordinal);
			Assert.DoesNotContain(target.Credentials.Password!, text, StringComparison.Ordinal);
		}
	}

	/// <summary>
	/// Verifies that an answer whose body cannot be redacted is recorded as the length of the body alone and never as it came, and that the request before it is kept.
	/// </summary>
	/// <param name="fault">How the answer is damaged.</param>
	[Theory]
	[InlineData("malformed")]
	[InlineData("html")]
	public async Task AnAnswerThatCannotBeRedacted_IsRecordedByItsLengthAlone(string fault)
	{
		await using RestConfContractHarness harness = Harness();
		harness.Server.Data.Seed("""{"ex:small":{"v":"canary-body-text"}}""");
		DeviceTarget target = harness.Target(HOST);

		// What the body of the unharmed answer weighs, which a damaged one with another content type keeps; the malformed one is the fixed text of the server.
		RestConfResponse clean = await harness.Client.GetAsync(target, new() { Path = "ex:small" }, Token);
		int length = fault == "malformed" ? "{\"broken\":<".Length : Encoding.UTF8.GetByteCount(clean.Payload!.Content);
		harness.Server.Faults.Add(fault == "malformed" ? RestConfFault.MalformedBody : RestConfFault.WrongContentType);

		_ = await Assert.ThrowsAnyAsync<NetTillerException>(() => harness.Client.GetAsync(target, new() { Path = "ex:small" }, Token));

		TranscriptEntry[] messages = [.. Messages(harness).TakeLast(2)];
		Assert.StartsWith("GET /restconf/data/ex:small\n", messages[0].Text, StringComparison.Ordinal);
		Assert.Equal($"[payload withheld: {length} bytes]", messages[1].Text);
		Assert.All(messages, static entry => Assert.DoesNotContain("canary-body-text", entry.Text, StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that a request that fails is recorded as an error with the correlation of the request and the kind of the failure.
	/// </summary>
	[Fact]
	public async Task AFailedRequest_IsRecordedAsAnErrorOfItsCorrelation()
	{
		await using RestConfContractHarness harness = Harness();
		harness.Server.Faults.Add(RestConfFault.ConnectionFailure);

		NetTillerException failure = await Assert.ThrowsAnyAsync<NetTillerException>(() => harness.Client.GetAsync(harness.Target(HOST), new() { Path = PATH }, Token));

		TranscriptEntry request = Assert.Single(harness.Sinks.TranscriptEntries, static entry => entry.Direction == TranscriptDirection.Write);
		TranscriptEntry error = Assert.Single(harness.Sinks.TranscriptEntries, static entry => entry.Direction == TranscriptDirection.Error && entry.Correlation is not null);
		Assert.Equal(request.Correlation, error.Correlation);
		Assert.Equal(failure.FailureKind.ToString(), error.Text);
		Assert.DoesNotContain(harness.Sinks.TranscriptEntries, static entry => entry.Direction == TranscriptDirection.Read);
	}

	/// <summary>
	/// Verifies that a dry run sends and records nothing, and that the reads of the library that a datastore needs are recorded inside the operation that asked for them, each pair with a correlation of its own.
	/// </summary>
	[Fact]
	public async Task TheReadsOfAnOperation_AreRecordedWithTheirOwnCorrelation_AndADryRunRecordsNothing()
	{
		await using RestConfContractHarness harness = Harness();
		harness.Server.Data.Seed("""{"ietf-yang-library:yang-library":{"datastore":[{"name":"ietf-datastores:operational","schema":"all"}]}}""");
		DeviceTarget target = harness.Target(HOST);

		_ = await harness.Client.GetAsync(target, new() { Path = PATH, DryRun = true }, Token);
		Assert.Empty(harness.Sinks.TranscriptEntries);

		_ = await harness.Client.GetAsync(target, new() { Path = PATH, Datastore = "ietf-datastores:operational" }, Token);

		TranscriptEntry[] messages = Messages(harness);
		Assert.True(messages.Length >= 4, "The reads of the library and the read of the data are recorded.");
		Assert.All(messages, static entry => Assert.Equal("restconf.get", entry.Operation));
		Assert.Contains("/restconf/ds/ietf-datastores:operational/", messages[^2].Text, StringComparison.Ordinal);
		string[] correlations = [.. messages.Where(static entry => entry.Direction == TranscriptDirection.Write).Select(static entry => entry.Correlation!)];
		Assert.Equal(messages.Length / 2, correlations.Distinct(StringComparer.Ordinal).Count());
	}

	/// <summary>
	/// Verifies that a body of about a million characters is recorded whole, and that one the redactor cannot take is recorded by its length: the transcript never holds more than its limit.
	/// </summary>
	/// <param name="characters">The length of the leaf.</param>
	/// <param name="whole">Whether the body is recorded.</param>
	[Theory]
	[InlineData(1_000_000, true)]
	[InlineData(1_048_500, false)]
	public async Task ALargeBody_IsRecordedWholeOrByItsLength_NeverBeyondTheLimit(int characters, bool whole)
	{
		await using RestConfContractHarness harness = Harness();
		harness.Server.Data.Seed($$$"""{"ex:big":{"v":"{{{new string('x', characters)}}}"}}""");

		RestConfResponse response = await harness.Client.GetAsync(harness.Target(HOST), new() { Path = "ex:big" }, Token);

		Assert.Equal(200, response.StatusCode);
		TranscriptEntry answer = Messages(harness)[1];
		Assert.Equal(whole, answer.Text!.StartsWith("HTTP 200\n", StringComparison.Ordinal));
		Assert.StartsWith(whole ? "HTTP 200\n" : "[payload withheld: ", answer.Text, StringComparison.Ordinal);
		Assert.True(answer.Text.Length <= ENTRY_LIMIT, "An entry holds at most 1,048,576 characters.");
	}

	/// <summary>
	/// Verifies that the key values of a secret list are masked in what the transcript records of the path, in the location that the device returns and in the target of an edit, and nowhere else.
	/// A key with an escape (RFC 8040 section 3.5.3 escapes the reserved characters of a key) is masked as the wire writes it and as it is decoded.
	/// </summary>
	/// <param name="wire">The key as the path writes it.</param>
	/// <param name="decoded">The key as the device holds it.</param>
	[Theory]
	[InlineData(KEY, KEY)]
	[InlineData("ge-0%2F0", "ge-0/0")]
	[InlineData("bob%40corp", "bob@corp")]
	public async Task TheKeyValuesOfASecretList_AreMaskedInEveryEntry(string wire, string decoded)
	{
		await using RestConfContractHarness harness = Harness();
		harness.Server.Data.DefineList("secret", "name");
		harness.Server.Data.Seed($$$"""{"ex:vault":{"secret":[{"name":"{{{decoded}}}","note":"n"}]}}""");
		DeviceTarget target = harness.Target(HOST);
		string path = $"ex:vault/secret={wire}";

		_ = await harness.Client.GetAsync(target, new() { Path = path }, Token);
		_ = await harness.Client.PostAsync(target, new() { Path = "ex:vault", Body = new() { Encoding = RestConfEncoding.Json, Content = """{"ex:secret":[{"name":"second-entry-0","note":"n"}]}""" } }, Token);
		_ = await harness.Client.PatchEditsAsync(target, new() { Path = "ex:vault", Edits = [new() { EditId = "a", Operation = RestConfEditOperation.Delete, Target = $"/secret={wire}" }] }, Token);

		string[] requests = [.. Messages(harness).Where(static entry => entry.Direction == TranscriptDirection.Write).Select(static entry => entry.Text!)];
		Assert.StartsWith($"GET /restconf/data/ex:vault/secret={MASK}\n", requests[0], StringComparison.Ordinal);
		// A value that the masker of the call finds inside a body is hidden by its mask, three asterisks.
		Assert.Contains("\"target\":\"/secret=***\"", requests[2], StringComparison.Ordinal);
		Assert.Contains($"/secret={wire}", harness.Server.Received[^1].Body, StringComparison.Ordinal);
		Assert.All(harness.Sinks.TranscriptEntries, entry =>
		{
			Assert.DoesNotContain(wire, entry.Text, StringComparison.Ordinal);
			Assert.DoesNotContain(decoded, entry.Text, StringComparison.Ordinal);
		});

		// The created entry is a second one: its key is masked in the location, and the key of the entry that is deleted is not repeated by the device either.
		string location = Messages(harness).Single(static entry => entry.Direction == TranscriptDirection.Read && entry.Text!.Contains("Location:", StringComparison.Ordinal)).Text!;
		Assert.Contains($"/secret={MASK}", location, StringComparison.Ordinal);
		Assert.DoesNotContain("second-entry-0", location, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a key with an escape in the location that a device returns is masked in the path, in the query and in the fragment, whatever status carries it.
	/// </summary>
	[Fact]
	public async Task ALocationWithAKey_IsMaskedInItsPathQueryAndFragment()
	{
		await using RestConfContractHarness harness = Harness();
		harness.Server.Data.DefineList("secret", "name");
		harness.Server.Faults.Add(RestConfFault.Redirect("https://other.invalid/restconf/data/ex:vault/secret=ge-0%2F0?point=%2Fex%3Avault%2Fsecret%3Dge-0%252F0&depth=1#/ex:vault/secret=ge-0%2F0"));

		_ = await Assert.ThrowsAnyAsync<NetTillerException>(() => harness.Client.GetAsync(harness.Target(HOST), new() { Path = "ex:vault/secret=ge-0%2F0" }, Token));

		string answer = Messages(harness)[1].Text!;
		Assert.StartsWith("HTTP 302\nLocation: https://other.invalid/restconf/data/ex:vault/secret=********?point=%2Fex%3Avault%2Fsecret%3D********&depth=1#/ex:vault/secret=********", answer, StringComparison.Ordinal);
		Assert.All(harness.Sinks.TranscriptEntries, static entry =>
		{
			Assert.DoesNotContain("ge-0%2F0", entry.Text, StringComparison.Ordinal);
			Assert.DoesNotContain("ge-0/0", entry.Text, StringComparison.Ordinal);
			Assert.DoesNotContain("ge-0%252F0", entry.Text, StringComparison.Ordinal);
		});
	}

	private static TranscriptEntry[] Messages(RestConfContractHarness harness) =>
		[.. harness.Sinks.TranscriptEntries.Where(static entry => entry.Direction is TranscriptDirection.Write or TranscriptDirection.Read)];

	private static RestConfPayload Json(string name, int mtu, string? password = null) => new()
	{
		Encoding = RestConfEncoding.Json,
		Content = $$"""{"ex:interface":[{"name":"{{name}}","mtu":{{mtu}}{{(password is null ? string.Empty : $",\"password\":\"{password}\"")}}}]}""",
	};

	private static string Echo(string message) => new JsonObject
	{
		["ietf-restconf:errors"] = new JsonObject
		{
			["error"] = new JsonArray(new JsonObject { ["error-type"] = "application", ["error-tag"] = "invalid-value", ["error-message"] = message }),
		},
	}.ToJsonString();

	private static RestConfContractHarness Harness()
	{
		RestConfContractHarness harness = new();
		harness.Server.Data.DefineList("interface", "name");
		harness.Server.Data.Seed($$$"""{"ex:interfaces":{"interface":[{"name":"eth0","mtu":1500,"password":"{{{SEED_LEAF}}}"}]}}""");
		return harness;
	}
}
