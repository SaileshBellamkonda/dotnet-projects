// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;

using GoldBull.Connections;

namespace GoldBull.Workflow.Steps.Http;

/// <summary>Covers what <c>Http/Upload</c> sends from a file, and what it refuses to send.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class HttpStepsUploadTests
{
	// The pipeline keeps the body of a request with authentication in memory and refuses a larger one.
	private const int SIGNED_BODY_LIMIT = 4 * 1024 * 1024;

	private static CancellationToken Cancel => TestContext.Current.CancellationToken;

	[Fact]
	public async Task AnUpload_SendsTheFile_WithItsLengthAndAContentType()
	{
		using HttpStepsFiles files = new();
		string source = await CreateAsync(files.Root, "report.txt", "file content").ConfigureAwait(true);
		using HttpStepsHost host = new(options => options.AllowedRoots.Add(files.Root));

		HttpResultV1 result = await host.UploadAsync(new HttpUploadRequestV1("crm", "files/1", source), Cancel).ConfigureAwait(true);
		await host.UploadAsync(
			new HttpUploadRequestV1(
				"crm", "files", source, "POST", new Dictionary<string, string> { ["q"] = "1" }, new Dictionary<string, string> { ["X-Tag"] = "t1" }, "text/csv")
			{
				IdempotencyKey = "k1",
				Timeout = TimeSpan.FromSeconds(3),
			},
			Cancel).ConfigureAwait(true);

		Assert.Equal("done", result.Text);
		(HttpRequestMessage first, string? body) = host.Sent[0];
		Assert.Equal(HttpMethod.Put, first.Method);
		Assert.Equal("file content", body);
		Assert.Equal("application/octet-stream", first.Content!.Headers.ContentType!.ToString());
		Assert.Equal("file content".Length, first.Content.Headers.ContentLength);

		HttpRequestMessage second = host.Sent[1].Request;
		Assert.Equal(HttpMethod.Post, second.Method);
		Assert.Equal(HttpStepsHost.BASE_ADDRESS + "files?q=1", second.RequestUri!.AbsoluteUri);
		Assert.Equal(["t1"], second.Headers.GetValues("X-Tag"));
		Assert.Equal("text/csv", second.Content!.Headers.ContentType!.ToString());
		Assert.True(second.Options.TryGetValue(ConnectionRequestOptions.IdempotencyKey, out string? key));
		Assert.Equal("k1", key);
		Assert.True(second.Options.TryGetValue(ConnectionRequestOptions.Timeout, out TimeSpan timeout));
		Assert.Equal(TimeSpan.FromSeconds(3), timeout);

		using FileStream exclusive = new(source, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
	}

	[Theory]
	[InlineData("no roots")]
	[InlineData("outside")]
	[InlineData("relative")]
	[InlineData("the root")]
	[InlineData("a folder")]
	[InlineData("a missing file")]
	[InlineData("a link that leads out")]
	public async Task AnUploadOfAFileThatMayNotBeRead_IsRefused_AndNothingIsSent(string fault)
	{
		using HttpStepsFiles files = new();
		await CreateAsync(files.Base, "secret.txt", "x").ConfigureAwait(true);
		string path = fault switch
		{
			"outside" => Path.Combine(files.Base, "secret.txt"),
			"relative" => "report.txt",
			"the root" => files.Root,
			"a folder" => Directory.CreateDirectory(Path.Combine(files.Root, "folder")).FullName,
			"a missing file" => Path.Combine(files.Root, "report.txt"),
			"a link that leads out" => Path.Combine(files.Root, "out", "secret.txt"),
			_ => await CreateAsync(files.Root, "report.txt", "x").ConfigureAwait(true),
		};
		if (fault == "a link that leads out")
		{
			HttpStepsFiles.Link(Path.Combine(files.Root, "out"), files.Base);
		}

		using HttpStepsHost host = new(options =>
		{
			if (fault != "no roots")
			{
				options.AllowedRoots.Add(files.Root);
			}
		});

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(
			() => host.UploadAsync(new HttpUploadRequestV1("crm", "x", path), Cancel)).ConfigureAwait(true);

		Assert.DoesNotContain(files.Base, failure.ToString(), StringComparison.Ordinal);
		Assert.Empty(host.Sent);
	}

	[Theory]
	[InlineData("../x", "PUT", null, null)]
	[InlineData("x", "not a method", null, null)]
	[InlineData("x", "PUT", "Content-Length", null)]
	[InlineData("x", "PUT", null, "not a type")]
	public async Task AnUploadRequestThatCannotBeSent_IsRefused_AndTheFileIsClosed(string path, string method, string? header, string? contentType)
	{
		using HttpStepsFiles files = new();
		string source = await CreateAsync(files.Root, "report.txt", "x").ConfigureAwait(true);
		using HttpStepsHost host = new(options => options.AllowedRoots.Add(files.Root));
		HttpUploadRequestV1 request = new(
			"crm", path, source, method, Headers: header is null ? null : new Dictionary<string, string> { [header] = "1" }, ContentType: contentType);

		await Assert.ThrowsAsync<StepFailureException>(() => host.UploadAsync(request, Cancel)).ConfigureAwait(true);

		Assert.Empty(host.Sent);
		using FileStream exclusive = new(source, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
	}

	[Fact]
	public async Task AnUploadThatIsAnsweredWithAnError_Fails_UnlessItIsAskedFor()
	{
		using HttpStepsFiles files = new();
		string source = await CreateAsync(files.Root, "report.txt", "x").ConfigureAwait(true);
		using HttpStepsHost host = new(options => options.AllowedRoots.Add(files.Root))
		{
			Respond = static () => new HttpResponseMessage(HttpStatusCode.Conflict) { Content = new StringContent("exists") },
		};

		ConnectionException failure = await HttpStepsHost.FailsWithAsync<ConnectionException>(
			() => host.UploadAsync(new HttpUploadRequestV1("crm", "x", source), Cancel)).ConfigureAwait(true);
		HttpResultV1 result = await host.UploadAsync(new HttpUploadRequestV1("crm", "x", source) { FailOnError = false }, Cancel).ConfigureAwait(true);

		Assert.Equal(ConnectionFailureReason.Rejected, failure.Reason);
		Assert.Equal(409, failure.StatusCode);
		Assert.Equal(409, result.StatusCode);
		Assert.Equal("exists", result.Text);
	}

	[Fact]
	public async Task AnUploadWhoseAnswerIsTooLarge_Fails()
	{
		using HttpStepsFiles files = new();
		string source = await CreateAsync(files.Root, "report.txt", "x").ConfigureAwait(true);
		using HttpStepsHost host = new(options =>
		{
			options.AllowedRoots.Add(files.Root);
			options.MaxInlineBytes = 3;
		});

		ConnectionException failure = await HttpStepsHost.FailsWithAsync<ConnectionException>(
			() => host.UploadAsync(new HttpUploadRequestV1("crm", "x", source), Cancel)).ConfigureAwait(true);

		Assert.Equal(ConnectionFailureReason.ResponseTooLarge, failure.Reason);
	}

	// A signed request is kept in memory by the pipeline, which refuses one above its cap before anything is sent.
	[Theory]
	[InlineData(SIGNED_BODY_LIMIT + 1, true)]
	[InlineData(1000, false)]
	public async Task ASignedUpload_IsBoundedByThePipeline(int length, bool refused)
	{
		using HttpStepsFiles files = new();
		string source = Path.Combine(files.Root, "large.bin");
		await File.WriteAllBytesAsync(source, new byte[length], Cancel).ConfigureAwait(true);
		using HttpStepsServer server = new(HttpStepsServer.Response("200 OK", "text/plain", "ok"));
		await using ServiceProvider services = HttpStepsPipeline.Create(
			server.Address, options => options.AllowedRoots.Add(files.Root), settings: [("Auth:Kind", "Bearer"), ("Auth:Token", "token-value")]);
		HttpUploadRequestV1 request = new("crm", "x", source);

		if (!refused)
		{
			HttpResultV1 result = await HttpStepsPipeline.UploadAsync(services, request, Cancel).ConfigureAwait(true);
			Assert.Equal("ok", result.Text);
			return;
		}

		ConnectionException failure = await HttpStepsHost.FailsWithAsync<ConnectionException>(
			() => HttpStepsPipeline.UploadAsync(services, request, Cancel)).ConfigureAwait(true);

		Assert.Equal(ConnectionFailureReason.RequestRefused, failure.Reason);
		Assert.Equal(0, server.Requests);
	}

	[Fact]
	public async Task AnUploadThroughAGuardedConnection_IsRefused_AndNothingIsSent()
	{
		using HttpStepsFiles files = new();
		string source = await CreateAsync(files.Root, "report.txt", "x").ConfigureAwait(true);
		using HttpStepsServer server = new(HttpStepsServer.Response("200 OK", "text/plain", "ok"));
		await using ServiceProvider services = HttpStepsPipeline.Create(
			server.Address,
			options => options.AllowedRoots.Add(files.Root),
			static collection => collection.AddSingleton(new GuardedConnectionType("http", ["Other/"])));

		ConnectionException failure = await HttpStepsHost.FailsWithAsync<ConnectionException>(
			() => HttpStepsPipeline.UploadAsync(services, new HttpUploadRequestV1("crm", "x", source), Cancel)).ConfigureAwait(true);

		Assert.Equal(ConnectionFailureReason.StepNotAllowed, failure.Reason);
		Assert.Equal(0, server.Requests);
	}

	private static async Task<string> CreateAsync(string folder, string name, string content)
	{
		string path = Path.Combine(folder, name);
		await File.WriteAllTextAsync(path, content, Cancel).ConfigureAwait(false);
		return path;
	}
}
