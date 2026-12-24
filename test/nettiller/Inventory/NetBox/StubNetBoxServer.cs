// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Text;

namespace GoldBull.NetTiller.Inventory.NetBox;

/// <summary>
/// A NetBox server that exists only in memory: it answers the collections the sources read and records what was asked. No socket is opened.
/// </summary>
internal sealed class StubNetBoxServer : HttpMessageHandler
{
	private const string DEVICES_PATH = "/api/dcim/devices/";

	private const string DEVICE_TYPES_PATH = "/api/dcim/device-types/";

	private const string LIFECYCLE_PATH = "/api/plugins/lifecycle/hardwarelifecycle/";

	/// <summary>Gets or sets the answer to the device listing, from its query.</summary>
	public Func<string, HttpResponseMessage> Devices { get; set; } = TwoCursorPages;

	/// <summary>Gets or sets the answer to the device type listing.</summary>
	public Func<HttpResponseMessage> DeviceTypes { get; set; } = static () => Fixture("device-types.json");

	/// <summary>Gets or sets the answer to the lifecycle listing of the plugin.</summary>
	public Func<HttpResponseMessage> Lifecycle { get; set; } = static () => Fixture("hardware-lifecycle.json");

	/// <summary>Gets the addresses asked for, in order.</summary>
	public List<Uri> Requests { get; } = [];

	/// <summary>Gets the authorization header of each request, in order.</summary>
	public List<string> Authorizations { get; } = [];

	/// <summary>Makes the server answer one device page that holds the items, as a server with cursor paging does.</summary>
	public void Holds(params IReadOnlyList<string> devices) =>
		Devices = _ => Json("{\"count\":null,\"next\":null,\"previous\":null,\"results\":[" + string.Join(',', devices) + "]}");

	/// <summary>Makes an answer from a fixture file.</summary>
	public static HttpResponseMessage Fixture(string name) => Json(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", name)));

	/// <summary>Makes an answer with a body and a status.</summary>
	public static HttpResponseMessage Json(string body, HttpStatusCode status = HttpStatusCode.OK) =>
		new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

	/// <summary>Answers as a server before cursor paging does: the same page by offset, whatever cursor is asked for.</summary>
	public static HttpResponseMessage OffsetPage(string query) => Fixture("devices-offset-page.json");

	/// <inheritdoc/>
	protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();
		Uri address = request.RequestUri!;
		lock (Requests)
		{
			Requests.Add(address);
			Authorizations.Add(string.Join(' ', request.Headers.TryGetValues("Authorization", out IEnumerable<string>? values) ? values : []));
		}

		Func<HttpResponseMessage> answer = address.AbsolutePath switch
		{
			DEVICES_PATH => () => Devices(address.Query),
			DEVICE_TYPES_PATH => DeviceTypes,
			LIFECYCLE_PATH => Lifecycle,
			_ => static () => Json("{\"detail\":\"Not found.\"}", HttpStatusCode.NotFound),
		};
		HttpResponseMessage response = answer();
		response.RequestMessage = request;
		return Task.FromResult(response);
	}

	// The first page ends at id 3, so a cursor past it asks for the second one.
	private static HttpResponseMessage TwoCursorPages(string query) =>
		Fixture(query.Contains("start=4", StringComparison.Ordinal) ? "devices-page-2.json" : "devices-page-1.json");
}
