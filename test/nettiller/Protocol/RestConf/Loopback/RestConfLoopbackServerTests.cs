// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;

namespace GoldBull.NetTiller.Protocol.RestConf.Loopback;

/// <summary>
/// Tests of the loopback RESTCONF server, so that a later failure of a client test points at the client. The expected behaviour comes from RFC 8040, RFC 9110 and RFC 7951.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2025:Ensure tasks using IDisposable instances complete before the instances are disposed", Justification = "Every read of a response is awaited before the end of the test disposes it.")]
public sealed class RestConfLoopbackServerTests : IDisposable
{
	private const string JSON = "application/yang-data+json";

	private const string XML = "application/yang-data+xml";

	private const string BASE = "https://device.invalid";

	private const string DATA = "/restconf/data";

	private const string INTERFACES = DATA + "/ex:interfaces";

	private const string ETH0 = INTERFACES + "/interface=eth0";

	private readonly ManualTimeProvider _time = new(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));

	private readonly RestConfLoopbackServer _server;

	private readonly HttpMessageInvoker _invoker;

	public RestConfLoopbackServerTests()
	{
		_server = new(_time);
		_server.Data.DefineList("interface", "name");
		_server.Data.DefineList("song", "artist", "title");
		_server.Data.DefineList("tag");
		_server.Data.Seed("""{"ex:interfaces":{"interface":[{"name":"eth0","mtu":1500}]}}""");
#pragma warning disable CA2000 // The invoker owns the handler and disposes it.
		_invoker = new(_server.CreateHandler());
#pragma warning restore CA2000
	}

	public void Dispose() => _invoker.Dispose();

	private async Task<HttpResponseMessage> SendAsync(string method, string path, string? body = null, string type = JSON, string? accept = null, Action<HttpRequestMessage>? change = null)
	{
		using HttpRequestMessage request = new(new HttpMethod(method), new Uri(BASE + path));
		if (body is not null)
		{
			request.Content = new StringContent(body, Encoding.UTF8, MediaTypeHeaderValue.Parse(type));
		}

		if (accept is not null)
		{
			request.Headers.Accept.ParseAdd(accept);
		}

		change?.Invoke(request);
		return await _invoker.SendAsync(request, TestContext.Current.CancellationToken);
	}

	private static Task<string> TextAsync(HttpResponseMessage response) => response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

	private static void AssertJson(string expected, string actual) => Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected), JsonNode.Parse(actual)), actual);

	/// <summary>
	/// Verifies the discovery documents (RFC 8040 sections 3.1 and 3.3) and that the server counts what it received.
	/// </summary>
	[Fact]
	public async Task Discovery_ServesHostMetaTheRootAndTheLibraryVersion()
	{
		// Act
		using HttpResponseMessage meta = await SendAsync("GET", "/.well-known/host-meta", accept: "application/xrd+xml");
		using HttpResponseMessage root = await SendAsync("GET", "/restconf");
		using HttpResponseMessage version = await SendAsync("GET", "/restconf/yang-library-version");

		// Assert
		Assert.Equal("application/xrd+xml", meta.Content.Headers.ContentType!.MediaType);
		Assert.Contains("<Link rel=\"restconf\" href=\"/restconf\"", await TextAsync(meta), StringComparison.Ordinal);
		AssertJson("""{"ietf-restconf:restconf":{"data":{},"operations":{},"yang-library-version":"2019-01-04"}}""", await TextAsync(root));
		AssertJson("""{"ietf-restconf:yang-library-version":"2019-01-04"}""", await TextAsync(version));
		Assert.Equal(3, _server.RequestsSeen);
		Assert.True(_server.BytesReceived > 0);
		Assert.Equal(1, _server.ConnectionsOpened);
	}

	/// <summary>
	/// Verifies that a replace is read back, that it creates with 201 and replaces with 204 (RFC 8040 section 4.5), and that the entity tag changes.
	/// </summary>
	[Fact]
	public async Task Put_ThenGet_RoundTrips()
	{
		// Arrange
		const string Body = """{"ex:interface":[{"name":"eth1","mtu":9000}]}""";

		// Act
		using HttpResponseMessage before = await SendAsync("GET", INTERFACES);
		using HttpResponseMessage created = await SendAsync("PUT", INTERFACES + "/interface=eth1", Body);
		using HttpResponseMessage replaced = await SendAsync("PUT", INTERFACES + "/interface=eth1", Body);
		using HttpResponseMessage read = await SendAsync("GET", INTERFACES + "/interface=eth1");

		// Assert
		Assert.Equal(HttpStatusCode.Created, created.StatusCode);
		Assert.Equal(HttpStatusCode.NoContent, replaced.StatusCode);
		AssertJson(Body, await TextAsync(read));
		Assert.NotEqual(before.Headers.ETag, read.Headers.ETag);
		Assert.NotNull(read.Content.Headers.LastModified);
	}

	/// <summary>
	/// Verifies that the key values of a replaced list entry must match the path (RFC 8040 section 4.5) and that nothing changes when they do not.
	/// </summary>
	[Fact]
	public async Task Put_WithAnotherKeyInTheBody_IsRefused_AndChangesNothing()
	{
		// Act
		using HttpResponseMessage response = await SendAsync("PUT", ETH0, """{"ex:interface":[{"name":"other"}]}""");
		using HttpResponseMessage read = await SendAsync("GET", ETH0);

		// Assert
		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		Assert.Contains("\"error-tag\":\"invalid-value\"", await TextAsync(response), StringComparison.Ordinal);
		AssertJson("""{"ex:interface":[{"name":"eth0","mtu":1500}]}""", await TextAsync(read));
	}

	/// <summary>
	/// Verifies the preconditions of RFC 9110 sections 13.1.1 and 13.1.4: a current tag passes, a stale or weak one and an older date give 412.
	/// </summary>
	[Fact]
	public async Task Write_WithAStalePrecondition_Is412()
	{
		// Arrange
		using HttpResponseMessage first = await SendAsync("GET", ETH0);
		string tag = first.Headers.ETag!.Tag;
		DateTimeOffset modified = first.Content.Headers.LastModified!.Value;
		const string Patch = """{"ex:interface":[{"name":"eth0","mtu":1400}]}""";

		// Act
		_time.Advance(TimeSpan.FromMinutes(1));
		using HttpResponseMessage current = await SendAsync("PATCH", ETH0, Patch, change: r => r.Headers.TryAddWithoutValidation("If-Match", tag));
		using HttpResponseMessage stale = await SendAsync("PATCH", ETH0, Patch, change: r => r.Headers.TryAddWithoutValidation("If-Match", tag));
		using HttpResponseMessage weak = await SendAsync("PATCH", ETH0, Patch, change: static r => r.Headers.TryAddWithoutValidation("If-Match", "W/\"r2-json\""));
		using HttpResponseMessage older = await SendAsync("DELETE", ETH0, change: r => r.Headers.IfUnmodifiedSince = modified);

		// Assert
		Assert.Equal(HttpStatusCode.NoContent, current.StatusCode);
		Assert.Equal(HttpStatusCode.PreconditionFailed, stale.StatusCode);
		Assert.Equal(HttpStatusCode.PreconditionFailed, weak.StatusCode);
		Assert.Equal(HttpStatusCode.PreconditionFailed, older.StatusCode);
	}

	/// <summary>
	/// Verifies that a create answers with the location of the child, percent-encoding the keys (RFC 8040 sections 3.5.3 and 4.4.1), and that creating it again is a 409.
	/// </summary>
	[Fact]
	public async Task Post_CreatesAChild_AndRefusesAnExistingOne()
	{
		// Arrange
		const string Body = """{"ex:interface":[{"name":"ge-0/0,1"}]}""";

		// Act
		using HttpResponseMessage created = await SendAsync("POST", INTERFACES, Body);
		using HttpResponseMessage again = await SendAsync("POST", INTERFACES, Body);
		using HttpResponseMessage read = await SendAsync("GET", created.Headers.Location!.AbsolutePath);

		// Assert
		Assert.Equal(HttpStatusCode.Created, created.StatusCode);
		Assert.Equal(BASE + INTERFACES + "/interface=ge-0%2F0%2C1", created.Headers.Location.AbsoluteUri);
		Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
		Assert.Contains("data-exists", await TextAsync(again), StringComparison.Ordinal);
		AssertJson(Body, await TextAsync(read));
	}

	/// <summary>
	/// Verifies a list with two keys and a leaf-list entry (RFC 8040 section 3.5.3), and that an entry is addressed by all its keys.
	/// </summary>
	[Fact]
	public async Task Keys_AddressListAndLeafListEntries()
	{
		// Arrange
		_server.Data.Seed("""{"ex:box":{"song":[{"artist":"a","title":""}],"tag":["x,y"]}}""");

		// Act
		using HttpResponseMessage song = await SendAsync("GET", DATA + "/ex:box/song=a,");
		using HttpResponseMessage tag = await SendAsync("GET", DATA + "/ex:box/tag=x%2Cy");
		using HttpResponseMessage partial = await SendAsync("GET", DATA + "/ex:box/song=a");

		// Assert
		AssertJson("""{"ex:song":[{"artist":"a","title":""}]}""", await TextAsync(song));
		AssertJson("""{"ex:tag":["x,y"]}""", await TextAsync(tag));
		Assert.Equal(HttpStatusCode.BadRequest, partial.StatusCode);
	}

	/// <summary>
	/// Verifies that a plain patch merges and does not create its target (RFC 8040 section 4.6.1), and that a delete removes one resource (section 4.7).
	/// </summary>
	[Fact]
	public async Task Patch_Merges_AndDelete_Removes()
	{
		// Act
		using HttpResponseMessage merged = await SendAsync("PATCH", ETH0, """{"ex:interface":[{"name":"eth0","enabled":true}]}""");
		using HttpResponseMessage read = await SendAsync("GET", ETH0);
		using HttpResponseMessage missing = await SendAsync("PATCH", INTERFACES + "/interface=no", """{"ex:interface":[{"name":"no"}]}""");
		using HttpResponseMessage deleted = await SendAsync("DELETE", ETH0);
		using HttpResponseMessage gone = await SendAsync("GET", ETH0);
		using HttpResponseMessage twice = await SendAsync("DELETE", ETH0);

		// Assert
		Assert.Equal(HttpStatusCode.NoContent, merged.StatusCode);
		AssertJson("""{"ex:interface":[{"name":"eth0","mtu":1500,"enabled":true}]}""", await TextAsync(read));
		Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
		Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
		Assert.Equal(HttpStatusCode.NotFound, gone.StatusCode);
		Assert.Equal(HttpStatusCode.NotFound, twice.StatusCode);
	}

	/// <summary>
	/// Verifies the XML view of the tree: a write and a read in XML of what JSON sees (RFC 8040 section 5.2).
	/// </summary>
	[Fact]
	public async Task Xml_WritesAndReadsTheSameTree()
	{
		// Arrange
		const string Body = """<interface xmlns="urn:loopback:ex"><name>eth2</name><mtu>1300</mtu></interface>""";

		// Act
		using HttpResponseMessage put = await SendAsync("PUT", INTERFACES + "/interface=eth2", Body, XML);
		using HttpResponseMessage xml = await SendAsync("GET", INTERFACES + "/interface=eth2", accept: XML);
		using HttpResponseMessage json = await SendAsync("GET", INTERFACES + "/interface=eth2");
		using HttpResponseMessage several = await SendAsync("GET", INTERFACES + "/interface", accept: XML);
		using HttpResponseMessage datastore = await SendAsync("GET", DATA, accept: XML);

		// Assert
		Assert.Equal(HttpStatusCode.Created, put.StatusCode);
		Assert.Equal(Body, await TextAsync(xml));
		AssertJson("""{"ex:interface":[{"name":"eth2","mtu":"1300"}]}""", await TextAsync(json));
		Assert.Equal(HttpStatusCode.BadRequest, several.StatusCode);
		Assert.StartsWith("<data xmlns=\"urn:ietf:params:xml:ns:yang:ietf-restconf\">", await TextAsync(datastore), StringComparison.Ordinal);
		Assert.NotEqual(xml.Headers.ETag, json.Headers.ETag);
	}

	/// <summary>
	/// Verifies the refusals of the protocol: media types (RFC 8040 section 5.2), an unknown query parameter (section 4.8), a method the resource does not take with its <c>Allow</c> header (RFC 9110 section 15.5.6), a bad
	/// body and clear text.
	/// </summary>
	[Fact]
	public async Task BadRequests_AreRefused()
	{
		// Act
		using HttpResponseMessage type = await SendAsync("PUT", ETH0, "{}", "text/plain");
		using HttpResponseMessage accept = await SendAsync("GET", ETH0, accept: "text/html");
		using HttpResponseMessage query = await SendAsync("GET", ETH0 + "?filter=x");
		using HttpResponseMessage repeated = await SendAsync("GET", ETH0 + "?depth=1&depth=2");
		using HttpResponseMessage method = await SendAsync("DELETE", DATA);
		using HttpResponseMessage malformed = await SendAsync("PATCH", ETH0, "{");

		// Assert
		Assert.Equal(HttpStatusCode.UnsupportedMediaType, type.StatusCode);
		Assert.Equal(HttpStatusCode.NotAcceptable, accept.StatusCode);
		Assert.Equal(HttpStatusCode.BadRequest, query.StatusCode);
		Assert.Equal(HttpStatusCode.BadRequest, repeated.StatusCode);
		Assert.Equal(HttpStatusCode.MethodNotAllowed, method.StatusCode);
		Assert.Contains("GET", method.Content.Headers.Allow);
		Assert.Contains("malformed-message", await TextAsync(malformed), StringComparison.Ordinal);
		_ = await Assert.ThrowsAsync<HttpRequestException>(async () =>
		{
			using HttpRequestMessage clear = new(HttpMethod.Get, new Uri("http://device.invalid/restconf"));
			using HttpResponseMessage never = await _invoker.SendAsync(clear, TestContext.Current.CancellationToken);
		});
	}

	/// <summary>
	/// Verifies that <c>OPTIONS</c> answers on the API resource and its version leaf as on the data resources, with <c>Accept-Patch</c> (RFC 8040 section 4.1).
	/// </summary>
	/// <param name="path">The resource.</param>
	[Theory]
	[InlineData("/restconf")]
	[InlineData("/restconf/yang-library-version")]
	[InlineData(DATA)]
	[InlineData(ETH0)]
	public async Task Options_AnswersOnEveryResource(string path)
	{
		// Act
		using HttpResponseMessage response = await SendAsync("OPTIONS", path);

		// Assert
		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Contains("GET", response.Content.Headers.Allow);
		Assert.True(response.Headers.Contains("Accept-Patch"));
	}

	/// <summary>
	/// Verifies that the YANG library of the advertised version is served (RFC 8040 section 3.3.3, RFC 8525 section 3).
	/// </summary>
	[Fact]
	public async Task YangLibrary_OfTheAdvertisedVersion_IsServed()
	{
		// Act
		using HttpResponseMessage response = await SendAsync("GET", DATA + "/ietf-yang-library:yang-library");
		string text = await TextAsync(response);

		// Assert
		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Contains("\"content-id\"", text, StringComparison.Ordinal);
		Assert.Contains("\"revision\":\"2019-01-04\"", text, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a delete removes a container or one instance, never a whole list or leaf-list, declared or not (RFC 8040 section 4.7).
	/// </summary>
	[Fact]
	public async Task Delete_RemovesOneInstanceOrANodeThatIsNoList()
	{
		// Arrange
		_server.Data.Seed("""{"ex:box":{"tag":["a","b"],"undeclared":[1,2],"lid":{"open":[null]},"mark":[null]}}""");

		// Act
		using HttpResponseMessage list = await SendAsync("DELETE", INTERFACES + "/interface");
		using HttpResponseMessage leafList = await SendAsync("DELETE", DATA + "/ex:box/tag");
		using HttpResponseMessage undeclared = await SendAsync("DELETE", DATA + "/ex:box/undeclared");
		using HttpResponseMessage empty = await SendAsync("DELETE", DATA + "/ex:box/mark");
		using HttpResponseMessage one = await SendAsync("DELETE", DATA + "/ex:box/tag=a");
		using HttpResponseMessage container = await SendAsync("DELETE", DATA + "/ex:box/lid");
		using HttpResponseMessage read = await SendAsync("GET", DATA + "/ex:box");

		// Assert
		Assert.Equal(HttpStatusCode.BadRequest, list.StatusCode);
		Assert.Equal(HttpStatusCode.BadRequest, leafList.StatusCode);
		Assert.Equal(HttpStatusCode.BadRequest, undeclared.StatusCode);
		Assert.Equal(HttpStatusCode.NoContent, empty.StatusCode);
		Assert.Equal(HttpStatusCode.NoContent, one.StatusCode);
		Assert.Equal(HttpStatusCode.NoContent, container.StatusCode);
		AssertJson("""{"ex:box":{"tag":["b"],"undeclared":[1,2]}}""", await TextAsync(read));
	}

	/// <summary>
	/// Verifies that an entity tag matches only in the encoding it was issued for, since each representation has its own (RFC 8040 section 3.4.1.2).
	/// </summary>
	[Fact]
	public async Task IfMatch_TakesOnlyTheTagOfItsEncoding()
	{
		// Arrange
		using HttpResponseMessage xml = await SendAsync("GET", ETH0, accept: XML);
		string tag = xml.Headers.ETag!.Tag;
		void IfMatch(HttpRequestMessage request) => request.Headers.TryAddWithoutValidation("If-Match", tag);

		// Act
		using HttpResponseMessage asJson = await SendAsync("PATCH", ETH0, """{"ex:interface":[{"name":"eth0","mtu":1400}]}""", change: IfMatch);
		using HttpResponseMessage asXml = await SendAsync("DELETE", ETH0, accept: XML, change: IfMatch);

		// Assert
		Assert.Equal(HttpStatusCode.PreconditionFailed, asJson.StatusCode);
		Assert.Equal(HttpStatusCode.NoContent, asXml.StatusCode);
	}

	/// <summary>
	/// Verifies that <c>before</c> and <c>after</c> need a <c>point</c>, and a <c>point</c> needs one of them (RFC 8040 sections 4.8.5 and 4.8.6).
	/// </summary>
	/// <param name="query">The query of the request.</param>
	/// <param name="status">The expected status.</param>
	[Theory]
	[InlineData("insert=first", 201)]
	[InlineData("insert=before&point=%2Fex%3Ainterfaces%2Finterface%3Deth0", 201)]
	[InlineData("insert=before", 400)]
	[InlineData("insert=after", 400)]
	[InlineData("point=%2Fex%3Ainterfaces%2Finterface%3Deth0", 400)]
	[InlineData("insert=last&point=%2Fex%3Ainterfaces%2Finterface%3Deth0", 400)]
	public async Task Insert_AndPoint_AreCrossChecked(string query, int status)
	{
		// Act
		using HttpResponseMessage response = await SendAsync("POST", INTERFACES + "?" + query, """{"ex:interface":[{"name":"eth9"}]}""");

		// Assert
		Assert.Equal((HttpStatusCode)status, response.StatusCode);
	}

	/// <summary>
	/// Verifies that each status can be set for the next request, with its error body in the asked encoding, and that the refused request changes nothing.
	/// </summary>
	/// <param name="status">The status.</param>
	/// <param name="accept">The media type asked for.</param>
	[Theory]
	[InlineData(400, JSON)]
	[InlineData(401, JSON)]
	[InlineData(403, XML)]
	[InlineData(404, JSON)]
	[InlineData(405, JSON)]
	[InlineData(409, XML)]
	[InlineData(412, JSON)]
	[InlineData(413, JSON)]
	[InlineData(415, JSON)]
	[InlineData(429, JSON)]
	[InlineData(503, XML)]
	public async Task Fault_Status_AnswersTheStatusOnce(int status, string accept)
	{
		// Arrange
		_server.Faults.Add(RestConfFault.Status(status));

		// Act
		using HttpResponseMessage response = await SendAsync("DELETE", ETH0, accept: accept);
		using HttpResponseMessage read = await SendAsync("GET", ETH0);

		// Assert
		Assert.Equal((HttpStatusCode)status, response.StatusCode);
		if (status is 415 or 429 or 503)
		{
			Assert.Empty(await TextAsync(response));
		}
		else
		{
			Assert.Equal(accept, response.Content.Headers.ContentType!.MediaType);
			Assert.Contains("error-tag", await TextAsync(response), StringComparison.Ordinal);
		}

		Assert.Equal(status == 401, response.Headers.WwwAuthenticate.Count > 0);
		Assert.Equal(status == 405, response.Content.Headers.Allow.Count > 0);
		Assert.Equal(status is 429 or 503, response.Headers.RetryAfter is not null);
		Assert.Equal(HttpStatusCode.OK, read.StatusCode);
	}

	/// <summary>
	/// Verifies the faults that damage a response: the request is carried out and the answer is wrong.
	/// </summary>
	[Fact]
	public async Task Fault_DamagedResponses()
	{
		// Arrange
		_server.Faults.Add(RestConfFault.MalformedBody);
		_server.Faults.Add(RestConfFault.WrongContentType);
		_server.Faults.Add(RestConfFault.BodyOfLength(5000));
		_server.Faults.Add(RestConfFault.WrongStatus(202));
		_server.Faults.Add(RestConfFault.Redirect("https://other.invalid/restconf"));
		_server.Faults.Add(RestConfFault.ConnectionFailure);

		// Act
		using HttpResponseMessage malformed = await SendAsync("GET", ETH0);
		using HttpResponseMessage wrongType = await SendAsync("GET", ETH0);
		using HttpResponseMessage large = await SendAsync("GET", ETH0);
		using HttpResponseMessage wrongStatus = await SendAsync("GET", ETH0);
		using HttpResponseMessage redirect = await SendAsync("GET", ETH0);

		// Assert
		string text = await TextAsync(malformed);
		_ = Assert.ThrowsAny<System.Text.Json.JsonException>(() => JsonNode.Parse(text));
		Assert.Equal("text/html", wrongType.Content.Headers.ContentType!.MediaType);
		Assert.Equal(5000, (await TextAsync(large)).Length);
		Assert.Equal(HttpStatusCode.Accepted, wrongStatus.StatusCode);
		Assert.Equal(HttpStatusCode.Found, redirect.StatusCode);
		Assert.Equal("https://other.invalid/restconf", redirect.Headers.Location!.AbsoluteUri);
		_ = await Assert.ThrowsAsync<HttpRequestException>(() => SendAsync("GET", ETH0));
	}

	/// <summary>
	/// Verifies a body that is cut after the headers, and one that only arrives when the clock has moved.
	/// </summary>
	[Fact]
	public async Task Fault_CutAndSlowBodies()
	{
		// Arrange
		_server.Faults.Add(RestConfFault.CutBody);
		_server.Faults.Add(RestConfFault.SlowBody(TimeSpan.FromSeconds(10)));

		// Act
		using HttpRequestMessage cutRequest = new(HttpMethod.Get, new Uri(BASE + ETH0));
		using HttpResponseMessage cut = await _invoker.SendAsync(cutRequest, TestContext.Current.CancellationToken);
		using HttpRequestMessage slowRequest = new(HttpMethod.Get, new Uri(BASE + ETH0));
		using HttpResponseMessage slow = await _invoker.SendAsync(slowRequest, TestContext.Current.CancellationToken);
		Task<string> reading = TextAsync(slow);
		bool early = reading.IsCompleted;
		_time.Advance(TimeSpan.FromSeconds(10));

		// Assert
		_ = await Assert.ThrowsAsync<HttpRequestException>(() => TextAsync(cut));
		Assert.False(early);
		Assert.Contains("eth0", await reading, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies the host-meta faults (RFC 8040 section 3.1: exactly one <c>restconf</c> link), and that a fault waits for the request it names.
	/// </summary>
	/// <param name="links">How many links the document holds.</param>
	[Theory]
	[InlineData(0)]
	[InlineData(2)]
	public async Task Fault_HostMetaLinks(int links)
	{
		// Arrange
		_server.Faults.Add(RestConfFault.HostMetaLinks(links), static request => request.RequestUri!.AbsolutePath == "/.well-known/host-meta");

		// Act
		using HttpResponseMessage other = await SendAsync("GET", ETH0);
		using HttpResponseMessage meta = await SendAsync("GET", "/.well-known/host-meta");

		// Assert
		Assert.Equal(HttpStatusCode.OK, other.StatusCode);
		Assert.Equal(links, (await TextAsync(meta)).Split("<Link ").Length - 1);
	}
}
