// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using System.Xml;
using System.Xml.Linq;

namespace GoldBull.NetTiller.Protocol.RestConf.Loopback;

/// <summary>A request as the server received it.</summary>
internal sealed record RestConfReceived(int Connection, string Method, Uri Address, string? Authorization, string? ContentType, string Accept, string? IfMatch, DateTimeOffset? IfUnmodifiedSince, string Body);

/// <summary>
/// A small RESTCONF server behind an <see cref="HttpMessageHandler"/>, so no socket is opened: host-meta, the root resource and the data resources of RFC 8040 sections 3 and 4 in JSON and XML, entity tags and
/// preconditions, the <c>errors</c> body of section 7 and faults on demand. It counts what reaches it, so that a test can assert that nothing was sent.
/// </summary>
/// <remarks>
/// It reads no YANG schema: a test declares its lists and its operations. The query parameters of section 4.8 are checked but do not shape the answer. Every data resource carries the entity tag and time
/// of the datastore, which section 3.5 allows.
/// </remarks>
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "A response and its content belong to the caller of the handler, which disposes them.")]
internal sealed partial class RestConfLoopbackServer(TimeProvider time, string rootPath = "/restconf") : LoopbackDeviceBase
{
	private const string HOST_META = "/.well-known/host-meta";

	private const string LIBRARY_VERSION = "2019-01-04";

	private const string JSON = "application/yang-data+json";

	private const string XML = "application/yang-data+xml";

	private readonly Lock _gate = new();

	private readonly List<RestConfReceived> _received = [];

	private DateTimeOffset _modified = time.GetUtcNow();

	private int _revision = 1;

	private int _connections;

	public RestConfDataTree Data { get; } = new();

	/// <summary>Gets or sets the <c>yang-library-version</c> that the API resource reports.</summary>
	public string LibraryVersion { get; set; } = LIBRARY_VERSION;

	public RestConfLoopbackFaults Faults { get; } = new();

	public IReadOnlyList<RestConfReceived> Received
	{
		get
		{
			lock (_gate)
			{
				return [.. _received];
			}
		}
	}

	/// <summary>Creates a handler, which stands for one connection of a client.</summary>
	public HttpMessageHandler CreateHandler()
	{
		NoteConnection();
		return new Handler(this, Interlocked.Increment(ref _connections));
	}

	private async Task<HttpResponseMessage> HandleAsync(int connection, HttpRequestMessage request, CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();
		Uri address = request.RequestUri!;

		// RFC 8040 section 2: there is no clear-text service.
		if (address.Scheme != Uri.UriSchemeHttps)
		{
			throw new HttpRequestException(HttpRequestError.ConnectionError, "Nothing listens without TLS.");
		}

		string body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
		NoteRequest($"{request.Method} {address.PathAndQuery}\n{body}");
		lock (_gate)
		{
			_received.Add(new(connection, request.Method.Method, address, request.Headers.Authorization?.ToString(), request.Content?.Headers.ContentType?.MediaType,
				request.Headers.Accept.ToString(), request.Headers.IfMatch.Count == 0 ? null : request.Headers.IfMatch.ToString(), request.Headers.IfUnmodifiedSince, body));
		}

		RestConfFault? fault = Faults.Take(request);
		bool xml = WantsXml(request);
		switch (fault?.Kind)
		{
			case RestConfFaultKind.ConnectionFailure:
				throw new HttpRequestException(HttpRequestError.ConnectionError, "The connection failed.");
			case RestConfFaultKind.Status:
				return Error(fault.Number, fault.Text ?? TagOf(fault.Number), xml);
			case RestConfFaultKind.ErrorBody:
				return Body(fault.Number, fault.Text!, fault.ContentType!);
			case RestConfFaultKind.Redirect:
				HttpResponseMessage moved = new((HttpStatusCode)fault.Number) { Content = new ByteArrayContent([]) };
				moved.Headers.Location = new Uri(fault.Text!, UriKind.RelativeOrAbsolute);
				return moved;
			default:
				break;
		}

		HttpResponseMessage response;
		try
		{
			lock (_gate)
			{
				response = address.AbsolutePath == HOST_META ? HostMeta(request, fault) : Serve(request, address, body, xml);
			}
		}
		catch (RestConfRefusal refusal)
		{
			response = Error(refusal.Status, TagOf(refusal.Status) is null ? null : refusal.Tag, xml);
		}

		response.Headers.CacheControl = new CacheControlHeaderValue { NoCache = true };
		return fault is null ? response : await DamageAsync(response, fault, cancellationToken).ConfigureAwait(false);
	}

	private async Task<HttpResponseMessage> DamageAsync(HttpResponseMessage response, RestConfFault fault, CancellationToken cancellationToken)
	{
		byte[] bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
		MediaTypeHeaderValue? type = response.Content.Headers.ContentType;
		HttpContent? damaged = null;
		switch (fault.Kind)
		{
			case RestConfFaultKind.WrongStatus:
				response.StatusCode = (HttpStatusCode)fault.Number;
				break;
			case RestConfFaultKind.MalformedBody:
				damaged = new ByteArrayContent(Encoding.UTF8.GetBytes("{\"broken\":<"));
				break;
			case RestConfFaultKind.WrongContentType:
				damaged = new ByteArrayContent(bytes);
				type = new MediaTypeHeaderValue("text/html");
				break;
			case RestConfFaultKind.BodyOfLength:
				damaged = new ByteArrayContent([.. Enumerable.Repeat((byte)' ', fault.Number)]);
				break;
			case RestConfFaultKind.CutBody:
				damaged = new StreamContent(new FaultyStream(bytes, time, TimeSpan.Zero, cut: true));
				break;
			case RestConfFaultKind.SlowBody:
				damaged = new StreamContent(new FaultyStream(bytes, time, fault.Delay, cut: false));
				break;
			default:
				break;
		}

		if (damaged is not null)
		{
			damaged.Headers.ContentType = type;
			response.Content = damaged;
		}

		return response;
	}

	// RFC 6415 section 3 and RFC 8040 section 3.1.
	private HttpResponseMessage HostMeta(HttpRequestMessage request, RestConfFault? fault)
	{
		if (request.Method != HttpMethod.Get)
		{
			return NotAllowed("GET", xml: false);
		}

		if (fault?.Kind == RestConfFaultKind.HostMetaBody)
		{
			return Body(200, fault.Text!, "application/xrd+xml");
		}

		string link = $"<Link rel=\"restconf\" href=\"{rootPath}\"/>";
		int links = fault?.Kind == RestConfFaultKind.HostMetaLinks ? fault.Number : 1;
		return Body(200, $"<XRD xmlns=\"http://docs.oasis-open.org/ns/xri/xrd-1.0\">{string.Concat(Enumerable.Repeat(link, links))}</XRD>", "application/xrd+xml");
	}

	private HttpResponseMessage Serve(HttpRequestMessage request, Uri address, string body, bool xml)
	{
		string path = address.AbsolutePath;
		bool read = request.Method == HttpMethod.Get || request.Method == HttpMethod.Head;
		CheckAccept(request);
		if (path == rootPath || path == $"{rootPath}/yang-library-version")
		{
			if (request.Method == HttpMethod.Options)
			{
				return Options("GET, HEAD, OPTIONS");
			}

			return read ? Headless(request, Root(path == rootPath, xml)) : NotAllowed("GET, HEAD, OPTIONS", xml);
		}

		string operations = $"{rootPath}/operations/";
		if (path.StartsWith(operations, StringComparison.Ordinal))
		{
			return Invoke(request, path[operations.Length..], xml);
		}

		string data = $"{rootPath}/data";
		if (path != data && !path.StartsWith(data + "/", StringComparison.Ordinal))
		{
			throw new RestConfRefusal(404, "invalid-value");
		}

		List<PathStep> steps = path.Length <= data.Length + 1 ? [] : RestConfDataTree.ParsePath(path[(data.Length + 1)..]);
		string allow = steps.Count == 0 ? "GET, HEAD, OPTIONS, POST, PUT, PATCH" : "GET, HEAD, OPTIONS, POST, PUT, PATCH, DELETE";
		if (request.Method == HttpMethod.Options)
		{
			return Options(allow);
		}

		if (!allow.Split(", ").Contains(request.Method.Method))
		{
			return NotAllowed(allow, xml);
		}

		CheckQuery(address.Query, read, request.Method == HttpMethod.Post || request.Method == HttpMethod.Put);
		// The encoding of the request is that of its body, or of the answer it asks for; an entity tag holds for one encoding.
		CheckPreconditions(request, steps, body.Length > 0 ? request.Content!.Headers.ContentType?.MediaType is XML or PATCH_XML : xml);
		if (read)
		{
			return Headless(request, Read(steps, xml));
		}

		if (request.Method == HttpMethod.Patch && request.Content?.Headers.ContentType?.MediaType is PATCH_JSON or PATCH_XML)
		{
			return ApplyPatch(request, path.Length <= data.Length + 1 ? string.Empty : path[(data.Length + 1)..], body, xml);
		}

		// An edit works on a copy that replaces the tree only when the whole request succeeds.
		JsonObject root = (JsonObject)Data.Root.DeepClone();
		HttpResponseMessage response;
		if (request.Method == HttpMethod.Delete)
		{
			response = Delete(root, steps);
		}
		else
		{
			(string module, string name, JsonNode? value) = Member(request, body);
			response = request.Method == HttpMethod.Post ? Create(root, steps, address, module, name, value)
				: request.Method == HttpMethod.Put ? Replace(root, steps, module, name, value)
				: Patch(root, steps, module, name, value);
		}

		Data.Root = root;
		_revision++;
		_modified = time.GetUtcNow();
		return response;
	}

	// RFC 8040 sections 3.3 and 3.3.3.
	private HttpResponseMessage Root(bool whole, bool xml)
	{
		if (xml)
		{
			XNamespace ns = "urn:ietf:params:xml:ns:yang:ietf-restconf";
			XElement version = new(ns + "yang-library-version", LibraryVersion);
			XElement document = whole ? new(ns + "restconf", new XElement(ns + "data"), new XElement(ns + "operations"), version) : version;
			return Body(200, document.ToString(SaveOptions.DisableFormatting), XML);
		}

		JsonObject json = whole
			? new() { ["ietf-restconf:restconf"] = new JsonObject { ["data"] = new JsonObject(), ["operations"] = new JsonObject(), ["yang-library-version"] = LibraryVersion } }
			: new() { ["ietf-restconf:yang-library-version"] = LibraryVersion };
		return Body(200, json.ToJsonString(), JSON);
	}

	// RFC 8525 section 3: the module set, its schema, the running datastore and the content identifier.
	private static JsonObject Library() => RestConfDataTree.ParseJson(
		$$$"""
		{"ietf-yang-library:yang-library":{
			"module-set":[{"name":"all","module":[{"name":"ietf-yang-library","revision":"{{{LIBRARY_VERSION}}}","namespace":"urn:ietf:params:xml:ns:yang:ietf-yang-library"}]}],
			"schema":[{"name":"all","module-set":["all"]}],
			"datastore":[{"name":"ietf-datastores:running","schema":"all"}],
			"content-id":"1"}}
		""");

	private HttpResponseMessage Read(List<PathStep> steps, bool xml)
	{
		string module = "ietf-restconf";
		string name = "data";
		JsonNode? value = Data.Root;
		if (steps.Count > 0)
		{
			// The advertised version names a YANG library, so one is served unless the test seeds its own.
			bool builtIn = steps is [{ Module: "ietf-yang-library", Name: "yang-library" }, ..] && !Data.Root.ContainsKey("ietf-yang-library:yang-library");
			Resource resource = Data.Find(builtIn ? Library() : Data.Root, steps, create: false);
			JsonNode node = resource.Node ?? throw new RestConfRefusal(404, "invalid-value");
			(module, name) = (resource.Module, resource.Step.Name);
			value = resource.Step.Keys is null ? node : new JsonArray(node.DeepClone());
		}

		string text;
		if (!xml)
		{
			text = new JsonObject { [$"{module}:{name}"] = value?.DeepClone() }.ToJsonString();
		}
		else
		{
			// RFC 8040 section 4.3: XML holds one instance.
			XElement[] elements = [.. RestConfDataTree.ToXml($"{module}:{name}", value, null)];
			text = elements is [XElement single] ? single.ToString(SaveOptions.DisableFormatting) : throw new RestConfRefusal(400, "invalid-value");
		}

		HttpResponseMessage response = Body(200, text, xml ? XML : JSON);
		response.Headers.ETag = new EntityTagHeaderValue(TagFor(xml));
		response.Content.Headers.LastModified = _modified;
		return response;
	}

	private string TagFor(bool xml) => string.Create(CultureInfo.InvariantCulture, $"\"r{_revision}-{(xml ? "xml" : "json")}\"");

	// RFC 9110 sections 13.1.1, 13.1.4 and 13.2.2: If-Match compares strongly and, when present, If-Unmodified-Since is ignored.
	private void CheckPreconditions(HttpRequestMessage request, List<PathStep> steps, bool xml)
	{
		bool failed;
		if (request.Headers.IfMatch.Count > 0)
		{
			bool exists = steps.Count == 0 || Data.Find((JsonObject)Data.Root.DeepClone(), steps, create: true).Node is not null;
			failed = !request.Headers.IfMatch.Any(tag => !tag.IsWeak && (tag.Tag == "*" ? exists : tag.Tag == TagFor(xml)));
		}
		else
		{
			// An HTTP date has whole seconds.
			failed = request.Headers.IfUnmodifiedSince is { } since && _modified.ToUnixTimeSeconds() > since.ToUnixTimeSeconds();
		}

		if (failed)
		{
			throw new RestConfRefusal(412, "operation-failed");
		}
	}

	// RFC 8040 section 4.8: each parameter once, on the methods that take it.
	private static void CheckQuery(string query, bool read, bool insert)
	{
		HashSet<string> seen = new(StringComparer.Ordinal);
		foreach (string pair in query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
		{
			string[] parts = pair.Split('=', 2);
			string value = parts.Length == 2 ? Uri.UnescapeDataString(parts[1]) : string.Empty;
			bool valid = parts[0] switch
			{
				"content" => read && value is "config" or "nonconfig" or "all",
				"depth" => read && (value == "unbounded" || (int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int depth) && depth is >= 1 and <= 65535)),
				"fields" => read && value.Length > 0,
				"with-defaults" => read && value is "report-all" or "trim" or "explicit" or "report-all-tagged",
				"insert" => insert && value is "first" or "last" or "before" or "after",
				"point" => insert && value.Length > 0,
				_ => false,
			};
			if (!valid || !seen.Add(parts[0]))
			{
				throw new RestConfRefusal(400, "invalid-value");
			}
		}

		// RFC 8040 sections 4.8.5 and 4.8.6: before and after need a point, and a point needs one of them.
		bool relative = query.TrimStart('?').Split('&').Any(static pair => pair is "insert=before" or "insert=after");
		if (relative != seen.Contains("point"))
		{
			throw new RestConfRefusal(400, "invalid-value");
		}
	}

	// RFC 8040 section 5.2.
	private static void CheckAccept(HttpRequestMessage request)
	{
		if (request.Headers.Accept.Count > 0 && !request.Headers.Accept.Any(static accept => accept.MediaType is JSON or XML or "*/*"))
		{
			throw new RestConfRefusal(406, "invalid-value");
		}
	}

	private static bool WantsXml(HttpRequestMessage request) => request.Headers.Accept.Count > 0
		? request.Headers.Accept.First().MediaType == XML
		: request.Content?.Headers.ContentType?.MediaType == XML;

	// The table of RFC 8040 section 7; a status that it does not list has no error tag, and the answer no body.
	private static string? TagOf(int status) => status switch
	{
		400 or 404 or 406 => "invalid-value",
		401 or 403 => "access-denied",
		405 or 501 => "operation-not-supported",
		409 => "data-exists",
		412 or 500 => "operation-failed",
		413 => "too-big",
		_ => null,
	};

	// RFC 8040 section 7.1, with the headers that RFC 9110 sections 15.5.2 and 15.5.6 and RFC 6585 section 4 give a status.
	private static HttpResponseMessage Error(int status, string? tag, bool xml)
	{
		string text = xml
			? $"<errors xmlns=\"urn:ietf:params:xml:ns:yang:ietf-restconf\"><error><error-type>protocol</error-type><error-tag>{tag}</error-tag></error></errors>"
			: new JsonObject { ["ietf-restconf:errors"] = new JsonObject { ["error"] = new JsonArray(new JsonObject { ["error-type"] = "protocol", ["error-tag"] = tag }) } }.ToJsonString();
		HttpResponseMessage response = tag is null ? Empty(status) : Body(status, text, xml ? XML : JSON);
		if (status == 401)
		{
			response.Headers.WwwAuthenticate.Add(new AuthenticationHeaderValue("Basic", "realm=\"loopback\""));
		}
		else if (status == 405)
		{
			_ = Allowed(response, "GET, HEAD, OPTIONS");
		}
		else if (status is 429 or 503)
		{
			response.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(1));
		}

		return response;
	}

	private static HttpResponseMessage NotAllowed(string allow, bool xml)
	{
		HttpResponseMessage response = Error(405, "operation-not-supported", xml);
		response.Content.Headers.Allow.Clear();
		return Allowed(response, allow);
	}

	private static HttpResponseMessage Allowed(HttpResponseMessage response, string allow)
	{
		foreach (string method in allow.Split(", "))
		{
			response.Content.Headers.Allow.Add(method);
		}

		return response;
	}

	// RFC 8040 section 4.1: the methods, and the media types of a patch.
	private static HttpResponseMessage Options(string allow)
	{
		HttpResponseMessage response = Allowed(Empty(200), allow);
		response.Headers.Add("Accept-Patch", $"{JSON}, {XML}");
		return response;
	}

	private static HttpResponseMessage Headless(HttpRequestMessage request, HttpResponseMessage response)
	{
		if (request.Method == HttpMethod.Head)
		{
			response.Content = new ByteArrayContent([]);
		}

		return response;
	}

	private static HttpResponseMessage Empty(int status) => new((HttpStatusCode)status) { Content = new ByteArrayContent([]) };

	private static HttpResponseMessage Body(int status, string text, string type)
	{
		ByteArrayContent content = new(Encoding.UTF8.GetBytes(text));
		content.Headers.ContentType = new MediaTypeHeaderValue(type);
		return new((HttpStatusCode)status) { Content = content };
	}

	private sealed class Handler(RestConfLoopbackServer server, int connection) : HttpMessageHandler
	{
		protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => server.HandleAsync(connection, request, cancellationToken);
	}

	// A body that arrives after a delay of the given clock, or stops half way.
	private sealed class FaultyStream(byte[] bytes, TimeProvider time, TimeSpan delay, bool cut) : MemoryStream(cut ? bytes[..(bytes.Length / 2)] : bytes, writable: false)
	{
		private bool _waited;

		public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
		{
			if (!_waited && delay > TimeSpan.Zero)
			{
				await Task.Delay(delay, time, cancellationToken).ConfigureAwait(false);
				_waited = true;
			}

			int read = Read(buffer.Span);
			return read == 0 && cut ? throw new IOException("The connection was cut.") : read;
		}

		public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) => ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

		public override async Task CopyToAsync(Stream destination, int bufferSize, CancellationToken cancellationToken)
		{
			byte[] buffer = new byte[bufferSize];
			for (int read; (read = await ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0;)
			{
				await destination.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
			}
		}
	}
}
