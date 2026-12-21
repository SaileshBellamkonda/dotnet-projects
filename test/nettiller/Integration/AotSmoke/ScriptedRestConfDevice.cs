// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Http.Headers;

namespace GoldBull.NetTiller.Integration.AotSmoke;

/// <summary>
/// A scripted RESTCONF device that lives in the process: an HTTP message handler that answers the reads and the replacement of one interface resource, in JSON or in XML, and records what it was asked.
/// </summary>
/// <remarks>
/// <para>
/// The handler stands where the connection of the HTTP exchange would be, so the code of the package that builds the request, reads the answer, decodes the payload and maps the status runs for real,
/// while the run needs neither a socket nor a certificate. The TLS and the socket handler are analysed for trimming and native compilation like the rest of the package, but the host does not run them.
/// </para>
/// <para>
/// The resource is <c>ietf-interfaces:interfaces/interface=eth0</c> under <c>/restconf/data</c> (RFC 8040 section 3.5). Any other resource is not found (RFC 8040 section 4.3).
/// A replacement (RFC 8040 section 4.5) answers 204, as the resource exists.
/// The exchange disposes its handler whenever the pool lets an exchange go; the base class releases nothing, so the one device serves every exchange of the credential domain.
/// </para>
/// </remarks>
internal sealed class ScriptedRestConfDevice : HttpMessageHandler
{
	/// <summary>The host name of the device.</summary>
	internal const string HOST = "device.invalid";

	/// <summary>The password of the account of the device; it must not appear on any output.</summary>
	internal const string ACCOUNT_PASSWORD = "Rc0nf-Pa55";

	/// <summary>The resource path that the device holds, relative to the data root.</summary>
	internal const string RESOURCE = "ietf-interfaces:interfaces/interface=eth0";

	private const string DATA_ROOT = "/restconf/data/";

	private const string JSON = "application/yang-data+json";

	private const string XML = "application/yang-data+xml";

	private const string RESOURCE_JSON = """{"ietf-interfaces:interface":[{"name":"eth0","mtu":1500}]}""";

	private const string RESOURCE_XML = """<interface xmlns="urn:ietf:params:xml:ns:yang:ietf-interfaces"><name>eth0</name><mtu>1500</mtu></interface>""";

	private const string NOT_FOUND = """{"ietf-restconf:errors":{"error":[{"error-type":"protocol","error-tag":"invalid-value"}]}}""";

	private readonly ConcurrentQueue<Received> _received = new();

	/// <summary>Gets what the device was asked, in the order the requests arrived.</summary>
	internal IReadOnlyList<Received> Requests => [.. _received];

	/// <inheritdoc />
	protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(request);

		string body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
		string path = request.RequestUri!.AbsolutePath;
		_received.Enqueue(new(request.Method.Method, path, request.Content?.Headers.ContentType?.MediaType, request.Headers.Authorization is not null, body.Length));

		bool known = path.StartsWith(DATA_ROOT, StringComparison.Ordinal) && string.Equals(path[DATA_ROOT.Length..], RESOURCE, StringComparison.Ordinal);
		bool wantsXml = request.Headers.Accept.FirstOrDefault()?.MediaType == XML;

		if (!known)
		{
			return Answer(HttpStatusCode.NotFound, JSON, NOT_FOUND);
		}

		if (request.Method == HttpMethod.Put)
		{
			return new HttpResponseMessage(HttpStatusCode.NoContent);
		}

		HttpResponseMessage response = Answer(HttpStatusCode.OK, wantsXml ? XML : JSON, wantsXml ? RESOURCE_XML : RESOURCE_JSON);
		response.Headers.ETag = new EntityTagHeaderValue("\"smoke-1\"");
		response.Content.Headers.LastModified = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);
		return response;
	}

	private static HttpResponseMessage Answer(HttpStatusCode status, string mediaType, string body) =>
		new(status) { Content = new StringContent(body, System.Text.Encoding.UTF8, mediaType) };

	/// <summary>One request that reached the device.</summary>
	/// <param name="Method">The method.</param>
	/// <param name="Path">The path of the address.</param>
	/// <param name="ContentType">The media type of the body, or <see langword="null"/> for a request without one.</param>
	/// <param name="Authorized">Whether the request carried an <c>Authorization</c> header; the value is never kept.</param>
	/// <param name="BodyLength">The length of the body in characters.</param>
	internal sealed record Received(string Method, string Path, string? ContentType, bool Authorized, int BodyLength);
}
