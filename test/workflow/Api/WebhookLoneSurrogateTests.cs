// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Serializing;

namespace GoldBull.Workflow.Api;

/// <summary>
/// JSON may escape half of a surrogate pair, as a sender that cuts a text inside an emoji does. No text can hold that half, so
/// a verified delivery reads it as U+FFFD and is otherwise unchanged. The signature still covers the bytes as sent.
/// </summary>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
public sealed class WebhookLoneSurrogateTests
{
	private static Dictionary<string, string?> GitHub() => new() { ["ci:Scheme"] = "GitHub" };

	/// <summary>The text of a value: a half that is alone, in any position and order, and what only looks like one.</summary>
	/// <param name="sent">The JSON string content as sent.</param>
	/// <param name="read">The text the workflow reads.</param>
	[Theory]
	[InlineData("""half \ud800 pair""", "half \uFFFD pair")]
	[InlineData("""half \udc00 pair""", "half \uFFFD pair")]
	[InlineData("""\uD800""", "\uFFFD")]
	[InlineData("""cut \ud83d""", "cut \uFFFD")]
	[InlineData("""\ude00\ud83d""", "\uFFFD\uFFFD")]
	[InlineData("""\ud83d\ud83d\ude00""", "\uFFFD\U0001F600")]
	[InlineData("""\ud83d\ude00 \uDBFF\uDFFF \ud800""", "\U0001F600 \U0010FFFF \uFFFD")]
	[InlineData("""\ud800\n\ud800x\udc00""", "\uFFFD\n\uFFFDx\uFFFD")]
	[InlineData("""\ud800\\udc00""", "\uFFFD\\udc00")]
	[InlineData("""\\ud800 \\\ud800 \u0041""", "\\ud800 \\\uFFFD A")]
	public async Task LoneSurrogateInAValue_StartsWithTheReplacementCharacter(string sent, string read)
	{
		using WebhookTestHost host = new(GitHub());

		using HttpResponseMessage response = await host.SendGitHubAsync("ci", $$"""{"text":"{{sent}}","list":[{"text":"{{sent}}"}]}""");

		Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
		JsonElement body = StartedInput(host).GetProperty("body");
		Assert.Equal(read, body.GetProperty("text").GetString());
		Assert.Equal(read, body.GetProperty("list")[0].GetProperty("text").GetString());
	}

	[Fact]
	public async Task LoneSurrogateInAPropertyName_StartsWithTheReplacementCharacter()
	{
		using WebhookTestHost host = new(GitHub());

		using HttpResponseMessage response = await host.SendGitHubAsync("ci", """{"a\ud800":{"\udc00b":1},"\ud83d\ude00":"\ud83d\ude00","n":7.50}""");

		Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
		JsonElement body = StartedInput(host).GetProperty("body");
		Assert.Equal(1, body.GetProperty("a\uFFFD").GetProperty("\uFFFDb").GetInt32());
		Assert.Equal("\U0001F600", body.GetProperty("\U0001F600").GetString());
		Assert.Equal("7.50", body.GetProperty("n").GetRawText());
	}

	/// <summary>Two names that differ only in their lone halves read as one, and a repeated name is refused.</summary>
	[Fact]
	public async Task NamesThatReadTheSame_AreRefusedAsRepeatedOnesAre()
	{
		using WebhookTestHost host = new(GitHub());

		using HttpResponseMessage response = await host.SendGitHubAsync("ci", """{"a\ud800":1,"a\udc00":2}""");

		Assert.Equal(HttpStatusCode.UnsupportedMediaType, response.StatusCode);
		Assert.Equal(0, host.Starts);
	}

	/// <summary>Slack's challenge, event type and delivery key are all taken from the body.</summary>
	/// <param name="sent">The body.</param>
	/// <param name="answer">The status of the answer.</param>
	/// <param name="eventType">The event type the workflow reads.</param>
	[Theory]
	[InlineData("""{"type":"a\ud800","event_id":"Ev1"}""", HttpStatusCode.Accepted, "a\uFFFD")]
	[InlineData("""{"type":"event_callback","event_id":"Ev\ud800","event":{"type":"\udc00"}}""", HttpStatusCode.Accepted, "\uFFFD")]
	[InlineData("""{"\ud800":1,"type":"event_callback","event_id":"Ev2","event":{"type":"message"}}""", HttpStatusCode.Accepted, "message")]
	public async Task LoneSurrogateInASlackEvent_StartsTheWorkflow(string sent, HttpStatusCode answer, string eventType)
	{
		using WebhookTestHost host = new(new Dictionary<string, string?> { ["chat:Scheme"] = "Slack" });

		using HttpResponseMessage response = await SendSlackAsync(host, sent);

		Assert.Equal(answer, response.StatusCode);
		Assert.Equal(eventType, StartedInput(host).GetProperty("eventType").GetString());
	}

	[Fact]
	public async Task LoneSurrogateInASlackChallenge_IsEchoedAsTheReplacementCharacter()
	{
		using WebhookTestHost host = new(new Dictionary<string, string?> { ["chat:Scheme"] = "Slack" });

		using HttpResponseMessage response = await SendSlackAsync(host, """{"type":"url_verification","challenge":"c\ud800"}""");

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Equal("c\uFFFD", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
		Assert.Equal(0, host.Starts);
	}

	[Fact]
	public async Task LoneSurrogate_PassesTheFilterAndTheProjection()
	{
		Dictionary<string, string?> hook = GitHub();
		hook["ci:Filter"] = "body.kind == 'x'";
		hook["ci:Input"] = "{text: body.text, names: keys(body)}";
		using WebhookTestHost host = new(hook);

		using HttpResponseMessage response = await host.SendGitHubAsync("ci", """{"kind":"x","text":"\ud800","\udc00":1}""");

		Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
		JsonElement input = StartedInput(host);
		Assert.Equal("\uFFFD", input.GetProperty("text").GetString());
		Assert.Equal(["kind", "text", "\uFFFD"], input.GetProperty("names").EnumerateArray().Select(static name => name.GetString()));
	}

	[Fact]
	public async Task LoneSurrogate_IsRelayedToARaisedEvent()
	{
		using WebhookTestHost host = new(new Dictionary<string, string?>
		{
			["pay:Scheme"] = "GitHub",
			["pay:Action"] = "RaiseEvent",
			["pay:EventName"] = "paid",
			["pay:InstanceIdExpression"] = "body.order",
		});
		host.Store.SnapshotsById = new Dictionary<string, WorkflowSnapshot> { ["order-42"] = RunFixtures.Snapshot(WorkflowStatus.Running) };

		using HttpResponseMessage response = await host.SendGitHubAsync("pay", """{"order":"order-42","note":"\ud800"}""");

		Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
		Assert.Equal("\uFFFD", StartedInput(host).GetProperty("data").GetProperty("body").GetProperty("note").GetString());
	}

	/// <summary>A half written as raw bytes is not UTF-8. It reaches the workflow as U+FFFD too.</summary>
	/// <param name="inName">Whether the bytes are in a property name or in a value.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task SurrogateAsRawBytes_StartsWithTheReplacementCharacter(bool inName)
	{
		using WebhookTestHost host = new(GitHub());
		byte[] body = [.. inName ? "{\"a"u8 : "{\"a\":\""u8, 0xED, 0xA0, 0x80, .. inName ? "\":1}"u8 : "\"}"u8];
		ByteArrayContent content = new(body);
		string signature = "sha256=" + Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(WebhookTestHost.SECRET), body));

		using HttpResponseMessage response = await host.SendAsync("ci", content, headers: [("X-Hub-Signature-256", signature)]);

		Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
		JsonProperty member = StartedInput(host).GetProperty("body").EnumerateObject().Single();
		Assert.All(inName ? member.Name[1..] : member.Value.GetString()!, static unit => Assert.Equal('\uFFFD', unit));
	}

	private static JsonElement StartedInput(WebhookTestHost host)
		=> JsonElement.Parse(((PreSerializedPayload)host.Client.LastStart!.Value.Input!).Text!);

	private static Task<HttpResponseMessage> SendSlackAsync(WebhookTestHost host, string body)
	{
		string timestamp = host.Time.GetUtcNow().ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
		byte[] signature = HMACSHA256.HashData(Encoding.UTF8.GetBytes(WebhookTestHost.SECRET), Encoding.UTF8.GetBytes($"v0:{timestamp}:{body}"));
		return host.SendAsync(
			"chat",
			new StringContent(body, Encoding.UTF8, "application/json"),
			headers: [("X-Slack-Request-Timestamp", timestamp), ("X-Slack-Signature", "v0=" + Convert.ToHexStringLower(signature))]);
	}
}
