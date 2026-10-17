// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui.Shell.Server;

/// <summary>
/// What of a browser the sign-in needs: cookies, redirects that are followed one by one, and two origins - the in-memory
/// application and the identity provider on a local port.
/// </summary>
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The browser owns its handlers; the caller owns the requests it gets.")]
internal sealed class TestBrowser : IDisposable
{
	/// <summary>
	/// The header that carries the address of a forwarder request as it was written, for the host to set as the raw request
	/// target: the in-memory server a test host runs on sets none, which Kestrel always does.
	/// </summary>
	public const string RAW_TARGET_HEADER = "X-Test-Raw-Target";

	private const int MAXIMUM_REDIRECTS = 10;

	private readonly CookieContainer _cookies = new() { MaxCookieSize = 64 * 1024, PerDomainCapacity = 100 };
	private readonly HttpMessageInvoker _application;
	private readonly HttpMessageInvoker _network;

	/// <summary>Creates a browser.</summary>
	/// <param name="application">The handler of the in-memory application.</param>
	public TestBrowser(HttpMessageHandler application)
	{
		_application = new HttpMessageInvoker(application, disposeHandler: true);
		_network = new HttpMessageInvoker(new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false }, disposeHandler: true);
	}

	/// <summary>Sends one request with the cookies of its address, and keeps the cookies of the answer.</summary>
	/// <param name="request">The request, with an absolute address.</param>
	/// <returns>The response, whose content is not read yet.</returns>
	public Task<HttpResponseMessage> SendAsync(HttpRequestMessage request)
		=> SendUntilAsync(request, Xunit.TestContext.Current.CancellationToken);

	/// <summary>Sends one request as <see cref="SendAsync"/> does, and stops waiting for the answer when told to.</summary>
	/// <param name="request">The request, with an absolute address.</param>
	/// <param name="cancellationToken">Leaves the request.</param>
	/// <returns>The response, whose content is not read yet.</returns>
	public async Task<HttpResponseMessage> SendUntilAsync(HttpRequestMessage request, CancellationToken cancellationToken)
	{
		Uri address = request.RequestUri!;
		string cookies = _cookies.GetCookieHeader(address);

		if (cookies.Length > 0)
		{
			request.Headers.Add("Cookie", cookies);
		}

		HttpMessageInvoker target = string.Equals(address.Host, new Uri(SignInTestHost.ORIGIN).Host, StringComparison.OrdinalIgnoreCase) ? _application : _network;
		HttpResponseMessage response = await target.SendAsync(request, cancellationToken).ConfigureAwait(true);

		if (response.Headers.TryGetValues("Set-Cookie", out IEnumerable<string>? setCookies))
		{
			foreach (string setCookie in setCookies)
			{
				_cookies.SetCookies(address, setCookie);
			}
		}

		return response;
	}

	/// <summary>Sends a request and follows the redirects of its answer with GET requests.</summary>
	/// <param name="request">The first request.</param>
	/// <returns>The last response, and every address requested.</returns>
	public async Task<(HttpResponseMessage Response, List<Uri> Visited)> FollowAsync(HttpRequestMessage request)
	{
		List<Uri> visited = [request.RequestUri!];
		HttpResponseMessage response = await SendAsync(request).ConfigureAwait(true);

		for (int redirect = 0; redirect < MAXIMUM_REDIRECTS; redirect++)
		{
			if ((int)response.StatusCode is not (>= 300 and < 400) || response.Headers.Location is not { } location)
			{
				return (response, visited);
			}

			Uri next = new(visited[^1], location);
			visited.Add(next);
			response.Dispose();

			using HttpRequestMessage follow = new(HttpMethod.Get, next);
			response = await SendAsync(follow).ConfigureAwait(true);
		}

		throw new InvalidOperationException($"More than {MAXIMUM_REDIRECTS} redirects, the last to {visited[^1]}.");
	}

	/// <summary>Opens an address of the application and follows its redirects.</summary>
	/// <param name="path">The path, with query.</param>
	/// <returns>The status, the body, and every address requested.</returns>
	public async Task<(HttpStatusCode Status, string Body, List<Uri> Visited)> NavigateAsync(string path)
	{
		using HttpRequestMessage request = new(HttpMethod.Get, new Uri(SignInTestHost.ORIGIN + path));
		(HttpResponseMessage response, List<Uri> visited) = await FollowAsync(request).ConfigureAwait(true);

		using (response)
		{
			string body = await response.Content.ReadAsStringAsync(Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);

			return (response.StatusCode, body, visited);
		}
	}

	/// <summary>Creates a call to the forwarder as the browser half of a host makes it.</summary>
	/// <param name="path">The path, with query.</param>
	/// <param name="method">The method; GET by default.</param>
	/// <returns>The request, with the anti-forgery header.</returns>
	public static HttpRequestMessage ForwarderRequest(string path, HttpMethod? method = null)
	{
		HttpRequestMessage request = new(method ?? HttpMethod.Get, new Uri(SignInTestHost.ORIGIN + path));
		request.Headers.Add(UiHostEndpoints.ANTI_FORGERY_HEADER_NAME, UiHostEndpoints.ANTI_FORGERY_HEADER_VALUE);
		request.Headers.Add(RAW_TARGET_HEADER, path);

		return request;
	}

	/// <inheritdoc/>
	public void Dispose()
	{
		_application.Dispose();
		_network.Dispose();
	}
}
