// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.IdentityModel.Tokens.Jwt;

using GoldBull.Ui.Shell.Server.Forwarding;

using Microsoft.AspNetCore.Http;

namespace GoldBull.Ui.Shell.Server;

public sealed partial class ForwarderTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AStream_ReachesTheCallerWhileTheApiIsStillSending()
	{
		await using UpstreamApi upstream = await UpstreamApi.StartAsync().ConfigureAwait(true);
		await using SignInTestHost host = await SignInTestHost.StartAsync([Orders(upstream)]).ConfigureAwait(true);
		using TestBrowser browser = await SignInAsync(host).ConfigureAwait(true);
		using CancellationTokenSource limit = Limit();

		using HttpResponseMessage response = await browser.SendAsync(StreamRequest(eventStream: true)).ConfigureAwait(true);
		await using Stream body = await response.Content.ReadAsStreamAsync(limit.Token).ConfigureAwait(true);
		string first = await ReadUntilAsync(body, "first", limit.Token).ConfigureAwait(true);

		// The API has not been told to go on, so what was read came through before the stream ended.
		Assert.Contains("data: first", first, StringComparison.Ordinal);
		Assert.DoesNotContain("second", first, StringComparison.Ordinal);

		upstream.Release.TrySetResult();
		Assert.Contains("second", await ReadUntilAsync(body, "second", limit.Token).ConfigureAwait(true), StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AnIdleEventStream_OutlivesTheActivityTimeout()
	{
		await using UpstreamApi upstream = await UpstreamApi.StartAsync().ConfigureAwait(true);
		upstream.StreamPause = TimeSpan.FromSeconds(3);
		await using SignInTestHost host = await SignInTestHost.StartAsync(
			[Orders(upstream)],
			options: static options => options.ForwarderActivityTimeout = TimeSpan.FromMilliseconds(500)).ConfigureAwait(true);
		using TestBrowser browser = await SignInAsync(host).ConfigureAwait(true);
		using CancellationTokenSource limit = Limit();

		using HttpResponseMessage response = await browser.SendAsync(StreamRequest(eventStream: true)).ConfigureAwait(true);
		await using Stream body = await response.Content.ReadAsStreamAsync(limit.Token).ConfigureAwait(true);

		Assert.Contains("second", await ReadUntilAsync(body, "second", limit.Token).ConfigureAwait(true), StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AnIdleCallThatIsNoEventStream_IsCutByTheActivityTimeout()
	{
		// The control of the test above: the shortened timeout does apply to other calls.
		await using UpstreamApi upstream = await UpstreamApi.StartAsync().ConfigureAwait(true);
		upstream.StreamPause = TimeSpan.FromSeconds(3);
		await using SignInTestHost host = await SignInTestHost.StartAsync(
			[Orders(upstream)],
			options: static options => options.ForwarderActivityTimeout = TimeSpan.FromMilliseconds(500)).ConfigureAwait(true);
		using TestBrowser browser = await SignInAsync(host).ConfigureAwait(true);
		using CancellationTokenSource limit = Limit();
		string received = string.Empty;

		try
		{
			using HttpResponseMessage response = await browser.SendAsync(StreamRequest(eventStream: false)).ConfigureAwait(true);
			await using Stream body = await response.Content.ReadAsStreamAsync(limit.Token).ConfigureAwait(true);
			received = await ReadUntilAsync(body, "second", limit.Token).ConfigureAwait(true);
		}
		catch (Exception exception) when (exception is IOException or HttpRequestException or OperationCanceledException && !limit.IsCancellationRequested)
		{
			// The forwarder gave up and ended the response.
		}

		Assert.DoesNotContain("second", received, StringComparison.Ordinal);
		await FinishedAsync(host, "/_api/orders/stream", limit.Token).ConfigureAwait(true);
		Assert.Contains(host.Warnings.Entries, static entry => entry.StartsWith("Forwarding a call", StringComparison.Ordinal));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ACallerThatLeavesAnOpenStream_IsNotLoggedAsAFailure()
	{
		await using UpstreamApi upstream = await UpstreamApi.StartAsync().ConfigureAwait(true);
		await using SignInTestHost host = await SignInTestHost.StartAsync([Orders(upstream)]).ConfigureAwait(true);
		using TestBrowser browser = await SignInAsync(host).ConfigureAwait(true);
		using CancellationTokenSource limit = Limit();
		int before = host.Warnings.Entries.Count;

		// As a page that follows an instance is left: its stream of events is closed while the API has more to send.
		using (HttpResponseMessage response = await browser.SendAsync(StreamRequest(eventStream: true)).ConfigureAwait(true))
		{
			await using Stream body = await response.Content.ReadAsStreamAsync(limit.Token).ConfigureAwait(true);
			await ReadUntilAsync(body, "first", limit.Token).ConfigureAwait(true);
		}

		await FinishedAsync(host, "/_api/orders/stream", limit.Token).ConfigureAwait(true);
		Assert.Empty(host.Warnings.Entries.Skip(before));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ACallerThatStopsWaitingForTheAnswer_IsNotLoggedAsAFailure()
	{
		await using UpstreamApi upstream = await UpstreamApi.StartAsync().ConfigureAwait(true);
		await using SignInTestHost host = await SignInTestHost.StartAsync([Orders(upstream)]).ConfigureAwait(true);
		using TestBrowser browser = await SignInAsync(host).ConfigureAwait(true);
		using CancellationTokenSource limit = Limit();
		using CancellationTokenSource leave = CancellationTokenSource.CreateLinkedTokenSource(limit.Token);
		int before = host.Warnings.Entries.Count;

		using HttpRequestMessage request = TestBrowser.ForwarderRequest("/_api/orders/silent");
		// Long enough for the call to reach the API, which the assertion below confirms.
		leave.CancelAfter(TimeSpan.FromSeconds(2));

		using HttpResponseMessage answer = await browser.SendUntilAsync(request, leave.Token).ConfigureAwait(true);

		// The API answers nothing, so only the caller leaving ends the call.
		Assert.False(answer.IsSuccessStatusCode);
		Assert.Contains(upstream.Requests, static received => received.Target.EndsWith("/api/silent", StringComparison.Ordinal));

		await FinishedAsync(host, "/_api/orders/silent", limit.Token).ConfigureAwait(true);
		Assert.Empty(host.Warnings.Entries.Skip(before));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SigningOut_CutsOffAStreamThatIsStillOpen()
	{
		await using UpstreamApi upstream = await UpstreamApi.StartAsync().ConfigureAwait(true);
		await using SignInTestHost host = await SignInTestHost.StartAsync([Orders(upstream)]).ConfigureAwait(true);
		using TestBrowser browser = await SignInAsync(host).ConfigureAwait(true);
		using CancellationTokenSource limit = Limit();
		using HttpResponseMessage response = await browser.SendAsync(StreamRequest(eventStream: true)).ConfigureAwait(true);
		await using Stream body = await response.Content.ReadAsStreamAsync(limit.Token).ConfigureAwait(true);
		await ReadUntilAsync(body, "first", limit.Token).ConfigureAwait(true);

		await SignInTests.SignOutAsync(browser).ConfigureAwait(true);

		// The API sends nothing more until it is released, so the stream ends only if the host cuts it off.
		Assert.DoesNotContain("second", await ReadUntilCutOffAsync(body, limit.Token).ConfigureAwait(true), StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ASessionThatExpires_CutsOffTheStreamItLeftOpen()
	{
		await using UpstreamApi upstream = await UpstreamApi.StartAsync().ConfigureAwait(true);
		await using SignInTestHost host = await SignInTestHost.StartAsync(
			[Orders(upstream)],
			options: static options => options.SessionIdleTimeout = TimeSpan.FromSeconds(5)).ConfigureAwait(true);
		using TestBrowser browser = await SignInAsync(host).ConfigureAwait(true);
		using CancellationTokenSource limit = Limit();
		using HttpResponseMessage response = await browser.SendAsync(StreamRequest(eventStream: true)).ConfigureAwait(true);
		await using Stream body = await response.Content.ReadAsStreamAsync(limit.Token).ConfigureAwait(true);
		await ReadUntilAsync(body, "first", limit.Token).ConfigureAwait(true);

		// Nothing else is asked of the host: the stream staying open is no use of the sign-in.
		string rest = await ReadUntilCutOffAsync(body, limit.Token).ConfigureAwait(true);
		(_, string whoami, _) = await browser.NavigateAsync("/test/whoami").ConfigureAwait(true);

		Assert.DoesNotContain("second", rest, StringComparison.Ordinal);
		Assert.Equal("anonymous", whoami);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WhenTheIdentityProviderEndsTheGrant_AnOpenStreamIsCutOff()
	{
		await using UpstreamApi upstream = await UpstreamApi.StartAsync().ConfigureAwait(true);
		await using SignInTestHost host = await SignInTestHost.StartAsync([Orders(upstream)]).ConfigureAwait(true);
		using TestBrowser browser = await SignInAsync(host).ConfigureAwait(true);
		using CancellationTokenSource limit = Limit();
		using HttpResponseMessage response = await browser.SendAsync(StreamRequest(eventStream: true)).ConfigureAwait(true);
		await using Stream body = await response.Content.ReadAsStreamAsync(limit.Token).ConfigureAwait(true);
		await ReadUntilAsync(body, "first", limit.Token).ConfigureAwait(true);
		host.IdentityProvider.RevokeAllRefreshTokens();

		// The next call needs a new token and learns that the grant is gone.
		using HttpResponseMessage next = await browser.SendAsync(TestBrowser.ForwarderRequest("/_api/orders/items")).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Unauthorized, next.StatusCode);
		Assert.DoesNotContain("second", await ReadUntilCutOffAsync(body, limit.Token).ConfigureAwait(true), StringComparison.Ordinal);
	}

	internal static HttpRequestMessage StreamRequest(bool eventStream)
	{
		HttpRequestMessage request = TestBrowser.ForwarderRequest("/_api/orders/stream");

		if (eventStream)
		{
			request.Headers.Add("Accept", "text/event-stream");
		}

		return request;
	}

	// Waits until the host has finished a request of the path, by which time that request has logged what it logs.
	private static async Task FinishedAsync(SignInTestHost host, string path, CancellationToken cancellationToken)
	{
		while (!string.Equals(await host.FinishedRequests.Reader.ReadAsync(cancellationToken).ConfigureAwait(true), path, StringComparison.Ordinal))
		{
			// Another request, such as one of the sign-in.
		}
	}

	internal static CancellationTokenSource Limit()
	{
		CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		limit.CancelAfter(TimeSpan.FromSeconds(30));

		return limit;
	}

	// Reads until the response ends or is cut off. The limit running out is neither, and fails the test.
	internal static async Task<string> ReadUntilCutOffAsync(Stream body, CancellationToken limit)
	{
		StringBuilder text = new();
		byte[] buffer = new byte[1024];

		try
		{
			int read;

			while ((read = await body.ReadAsync(buffer, limit).ConfigureAwait(true)) > 0)
			{
				text.Append(Encoding.UTF8.GetString(buffer, 0, read));
			}
		}
		catch (Exception exception) when (exception is IOException or HttpRequestException or OperationCanceledException && !limit.IsCancellationRequested)
		{
			// Cut off.
		}

		return text.ToString();
	}

	internal static async Task<string> ReadUntilAsync(Stream body, string marker, CancellationToken cancellationToken)
	{
		StringBuilder text = new();
		byte[] buffer = new byte[1024];

		while (!text.ToString().Contains(marker, StringComparison.Ordinal))
		{
			int read = await body.ReadAsync(buffer, cancellationToken).ConfigureAwait(true);

			if (read == 0)
			{
				break;
			}

			text.Append(Encoding.UTF8.GetString(buffer, 0, read));
		}

		return text.ToString();
	}
}
