// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Nodes;

namespace GoldBull.Workflow.Steps.Http;

/// <summary>Covers what <c>Http/Send</c> sends, and what it refuses to send.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class HttpStepsRequestTests
{
	private static CancellationToken Cancel => TestContext.Current.CancellationToken;

	// The address is a connection plus a path below it: an address of its own, a dot segment and its encodings are refused.
	[Theory]
	[InlineData("//evil.example.test/x")]
	[InlineData("https://evil.example.test/x")]
	[InlineData("../x")]
	[InlineData("a/./b")]
	[InlineData("a/%2e%2e/b")]
	[InlineData("%252e%252e%252fx")]
	[InlineData("a\\..\\b")]
	public async Task APathThatLeavesTheAddress_IsRefused_AndNothingIsSent(string path)
	{
		using HttpStepsHost host = new();

		ConnectionException refused = await HttpStepsHost.FailsWithAsync<ConnectionException>(
			() => host.SendAsync(new HttpSendRequestV1("crm", "GET", path), Cancel)).ConfigureAwait(true);

		Assert.Equal(ConnectionFailureReason.RequestRefused, refused.Reason);
		Assert.Empty(host.Sent);
	}

	[Fact]
	public async Task TheMethodThePathAndTheEscapedQuery_AreSent()
	{
		using HttpStepsHost host = new();

		await host.SendAsync(
			new HttpSendRequestV1("crm", "DELETE", "/items/1?a=b", new Dictionary<string, string> { ["q q"] = "x&y=/z" }, new Dictionary<string, string> { ["X-Tag"] = "t1" }),
			Cancel).ConfigureAwait(true);

		HttpRequestMessage request = Assert.Single(host.Sent).Request;
		Assert.Equal(HttpMethod.Delete, request.Method);
		Assert.Equal(HttpStepsHost.BASE_ADDRESS + "items/1?a=b&q%20q=x%26y%3D%2Fz", request.RequestUri!.AbsoluteUri);
		Assert.Equal(["t1"], request.Headers.GetValues("X-Tag"));
	}

	// Credentials come from the connection, and the headers of the connection and of the body are not the caller's to set.
	[Theory]
	[InlineData("Authorization", "Bearer x")]
	[InlineData("proxy-authorization", "Basic x")]
	[InlineData("Cookie", "a=b")]
	[InlineData("Cookie2", "a=b")]
	[InlineData("Authentication", "x")]
	[InlineData("X-Api-Key", "x")]
	[InlineData("x_api_key", "x")]
	[InlineData("Api-Key", "x")]
	[InlineData("ApiKey", "x")]
	[InlineData("X-Api-Token", "x")]
	[InlineData("X-Auth-Token", "x")]
	[InlineData("X-Access-Token", "x")]
	[InlineData("Private-Token", "x")]
	[InlineData("X-Gitlab-Token", "x")]
	[InlineData("X-Vault-Token", "x")]
	[InlineData("X-Amz-Security-Token", "x")]
	[InlineData("X-Goog-Api-Key", "x")]
	[InlineData("Ocp-Apim-Subscription-Key", "x")]
	[InlineData("Host", "evil.example.test")]
	[InlineData("Content-Length", "1")]
	[InlineData("Content-Type", "text/xml")]
	[InlineData("Transfer-Encoding", "chunked")]
	[InlineData("Connection", "close")]
	[InlineData("X-Tag", "a\r\nAuthorization: x")]
	[InlineData("X Tag", "a")]
	public async Task AForbiddenOrMalformedHeader_IsRefused_AndNothingIsSent(string name, string value)
	{
		using HttpStepsHost host = new();

		await HttpStepsHost.FailsWithAsync<ArgumentException>(
			() => host.SendAsync(new HttpSendRequestV1("crm", "GET", "x", Headers: new Dictionary<string, string> { [name] = value }), Cancel)).ConfigureAwait(true);

		Assert.Empty(host.Sent);
	}

	[Fact]
	public async Task ATextBody_IsSentWithItsContentType()
	{
		using HttpStepsHost host = new();

		await host.SendAsync(new HttpSendRequestV1("crm", "POST", "x", Body: new HttpBodyV1(Text: "hello")), Cancel).ConfigureAwait(true);
		await host.SendAsync(new HttpSendRequestV1("crm", "POST", "x", Body: new HttpBodyV1(Text: "<a/>", ContentType: "application/xml")), Cancel).ConfigureAwait(true);

		Assert.Equal("text/plain; charset=utf-8", host.Sent[0].Request.Content!.Headers.ContentType!.ToString());
		Assert.Equal("hello", host.Sent[0].Body);
		Assert.Equal("application/xml", host.Sent[1].Request.Content!.Headers.ContentType!.ToString());
	}

	[Fact]
	public async Task AJsonAndAFormBody_AreSentAsSuch()
	{
		using HttpStepsHost host = new();

		await host.SendAsync(new HttpSendRequestV1("crm", "POST", "x", Body: new HttpBodyV1(Json: JsonNode.Parse("""{"a":1}"""))), Cancel).ConfigureAwait(true);
		await host.SendAsync(
			new HttpSendRequestV1("crm", "POST", "x", Body: new HttpBodyV1(Form: new Dictionary<string, string> { ["a b"] = "c&d" })), Cancel).ConfigureAwait(true);

		Assert.Equal("application/json", host.Sent[0].Request.Content!.Headers.ContentType!.MediaType);
		Assert.Equal("""{"a":1}""", host.Sent[0].Body);
		Assert.Equal("application/x-www-form-urlencoded", host.Sent[1].Request.Content!.Headers.ContentType!.MediaType);
		Assert.Equal("a+b=c%26d", host.Sent[1].Body);
	}

	[Fact]
	public async Task AMultipartBody_HoldsValuesContentAndFilesOfAnAllowedRoot()
	{
		using TempFolder root = new();
		string file = Path.Combine(root.Path, "report.txt");
		await File.WriteAllTextAsync(file, "from-disk", Cancel).ConfigureAwait(true);
		using HttpStepsHost host = new(options => options.AllowedRoots.Add(root.Path));

		await host.SendAsync(
			new HttpSendRequestV1("crm", "POST", "x", Body: new HttpBodyV1(Parts:
			[
				new HttpPartV1("note", Value: "hi"),
				new HttpPartV1("blob", ContentBase64: Convert.ToBase64String("abc"u8), FileName: "b.bin", ContentType: "application/x-thing"),
				new HttpPartV1("file", LocalPath: file),
			])),
			Cancel).ConfigureAwait(true);

		string body = Assert.Single(host.Sent).Body!;
		Assert.Contains("name=note", body, StringComparison.Ordinal);
		Assert.Contains("filename=b.bin", body, StringComparison.Ordinal);
		Assert.Contains("application/x-thing", body, StringComparison.Ordinal);
		Assert.Contains("abc", body, StringComparison.Ordinal);
		Assert.Contains("filename=report.txt", body, StringComparison.Ordinal);
		Assert.Contains("from-disk", body, StringComparison.Ordinal);
	}

	[Fact]
	public async Task AFileOutsideTheAllowedRoots_IsRefused_AndNothingIsSent()
	{
		using TempFolder root = new();
		using TempFolder other = new();
		string file = Path.Combine(other.Path, "secret.txt");
		await File.WriteAllTextAsync(file, "x", Cancel).ConfigureAwait(true);
		using HttpStepsHost allowed = new(options => options.AllowedRoots.Add(root.Path));
		using HttpStepsHost none = new();
		HttpSendRequestV1 request = new("crm", "POST", "x", Body: new HttpBodyV1(Parts: [new HttpPartV1("file", LocalPath: file)]));

		StepFailureException outside = await Assert.ThrowsAsync<StepFailureException>(() => allowed.SendAsync(request, Cancel)).ConfigureAwait(true);
		StepFailureException rootless = await Assert.ThrowsAsync<StepFailureException>(() => none.SendAsync(request, Cancel)).ConfigureAwait(true);

		// The failure is kept in the history, and the resolved path can show where a link leads: neither it nor the refusal that holds it goes on.
		foreach (StepFailureException failure in (StepFailureException[])[outside, rootless])
		{
			Assert.Contains("local path", failure.Message, StringComparison.Ordinal);
			Assert.Null(failure.InnerException);
			Assert.DoesNotContain("secret.txt", failure.ToString(), StringComparison.Ordinal);
		}

		Assert.Empty(allowed.Sent);
		Assert.Empty(none.Sent);
	}

	// A file that stays open cannot be opened without sharing, on Windows by the sharing mode and on Unix by the lock .NET takes.
	[Fact]
	public async Task AFilePartWithAContentTypeThatIsNotValid_LeavesTheFileClosed()
	{
		using TempFolder root = new();
		string file = Path.Combine(root.Path, "report.txt");
		await File.WriteAllTextAsync(file, "x", Cancel).ConfigureAwait(true);
		using HttpStepsHost host = new(options => options.AllowedRoots.Add(root.Path));

		await HttpStepsHost.FailsWithAsync<ArgumentException>(() => host.SendAsync(
			new HttpSendRequestV1("crm", "POST", "x", Body: new HttpBodyV1(Parts: [new HttpPartV1("file", LocalPath: file, ContentType: "not a type")])),
			Cancel)).ConfigureAwait(true);

		using FileStream exclusive = new(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
		Assert.Empty(host.Sent);
	}

	[Fact]
	public async Task ABodyWithTwoForms_OrAPartWithTwoContents_IsRefused()
	{
		using HttpStepsHost host = new();
		HttpBodyV1[] refused =
		[
			new(),
			new(Text: "a", Form: new Dictionary<string, string>()),
			new(Parts: [new HttpPartV1("a")]),
			new(Parts: [new HttpPartV1("a", Value: "v", ContentBase64: "YQ==")]),
			new(Parts: [new HttpPartV1("a\r\nb", Value: "v")]),
		];

		foreach (HttpBodyV1 body in refused)
		{
			await HttpStepsHost.FailsWithAsync<ArgumentException>(
				() => host.SendAsync(new HttpSendRequestV1("crm", "POST", "x", Body: body), Cancel)).ConfigureAwait(true);
		}

		Assert.Empty(host.Sent);
	}

	// The connection repeats a write only when it carries a key, so the step passes the key and the default retry mode on.
	[Fact]
	public async Task TheOptionsOfARequest_ArePassedToTheConnection()
	{
		using HttpStepsHost host = new();

		await host.SendAsync(
			new HttpSendRequestV1("crm", "POST", "x") { IdempotencyKey = "k1", Timeout = TimeSpan.FromSeconds(3), MaxResponseBytes = 100 }, Cancel).ConfigureAwait(true);
		await host.SendAsync(new HttpSendRequestV1("crm", "POST", "x"), Cancel).ConfigureAwait(true);

		HttpRequestOptions first = host.Sent[0].Request.Options;
		Assert.True(first.TryGetValue(ConnectionRequestOptions.IdempotencyKey, out string? key));
		Assert.Equal("k1", key);
		Assert.True(first.TryGetValue(ConnectionRequestOptions.RetryMode, out ConnectionRetryMode mode));
		Assert.Equal(ConnectionRetryMode.Default, mode);
		Assert.True(first.TryGetValue(ConnectionRequestOptions.Timeout, out TimeSpan timeout));
		Assert.Equal(TimeSpan.FromSeconds(3), timeout);
		Assert.True(first.TryGetValue(ConnectionRequestOptions.MaxResponseBytes, out long bytes));
		Assert.Equal(100, bytes);
		Assert.False(host.Sent[1].Request.Options.TryGetValue(ConnectionRequestOptions.IdempotencyKey, out _));
	}

	[Theory]
	[InlineData(0, null)]
	[InlineData(null, 0)]
	public async Task ALimitThatIsNotPositive_IsRefused(int? seconds, int? bytes)
	{
		using HttpStepsHost host = new();

		await HttpStepsHost.FailsWithAsync<ArgumentException>(() => host.SendAsync(
			new HttpSendRequestV1("crm", "GET", "x") { Timeout = seconds is int value ? TimeSpan.FromSeconds(value) : null, MaxResponseBytes = bytes },
			Cancel)).ConfigureAwait(true);

		Assert.Empty(host.Sent);
	}

	// An abort or a timeout of the engine is no failure of the step, so it is not wrapped.
	[Fact]
	public async Task ACancellationByTheCaller_IsNotAFailure()
	{
		using HttpStepsHost host = new() { Respond = static () => throw new OperationCanceledException() };
		using CancellationTokenSource source = CancellationTokenSource.CreateLinkedTokenSource(Cancel);
		await source.CancelAsync().ConfigureAwait(true);

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => host.SendAsync(new HttpSendRequestV1("crm", "GET", "x"), source.Token)).ConfigureAwait(true);
	}

	private sealed class TempFolder : IDisposable
	{
		public string Path { get; } = Directory.CreateTempSubdirectory("goldbull-http-").FullName;

		public void Dispose() => Directory.Delete(Path, recursive: true);
	}
}
