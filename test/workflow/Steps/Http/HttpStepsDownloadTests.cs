// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;

using GoldBull.Connections;

namespace GoldBull.Workflow.Steps.Http;

/// <summary>Covers what <c>Http/Download</c> writes, what it refuses before sending, and that a failed download leaves nothing behind.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class HttpStepsDownloadTests
{
	private const string BODY = "the report";

	private static CancellationToken Cancel => TestContext.Current.CancellationToken;

	[Fact]
	public async Task ADownload_WritesTheBodyToTheFile_AndReportsIt()
	{
		using HttpStepsFiles files = new();
		string target = Path.Combine(files.Root, "report.txt");
		using HttpStepsHost host = new(options => options.AllowedRoots.Add(files.Root)) { Respond = static () => Answer(BODY) };

		HttpDownloadResultV1 result = await host.DownloadAsync(
			new HttpDownloadRequestV1("crm", "reports/1", target, new Dictionary<string, string> { ["q"] = "a b" }, new Dictionary<string, string> { ["X-Tag"] = "t1" }),
			Cancel).ConfigureAwait(true);

		Assert.Equal(BODY, await File.ReadAllTextAsync(target, Cancel).ConfigureAwait(true));
		Assert.Equal(200, result.StatusCode);
		Assert.Equal(target, result.LocalPath);
		Assert.Equal(BODY.Length, result.ByteCount);
		Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(BODY))), result.Sha256);
		Assert.Equal("text/plain", result.ContentType);
		Assert.Equal("v", result.Headers["X-Extra"]);
		Assert.Equal([files.Root, target], files.Entries);

		HttpRequestMessage sent = Assert.Single(host.Sent).Request;
		Assert.Equal(HttpMethod.Get, sent.Method);
		Assert.Equal(HttpStepsHost.BASE_ADDRESS + "reports/1?q=a%20b", sent.RequestUri!.AbsoluteUri);
		Assert.Equal(["t1"], sent.Headers.GetValues("X-Tag"));
		Assert.True(sent.Options.TryGetValue(ConnectionRequestOptions.Streaming, out bool streaming) && streaming);
	}

	[Theory]
	[InlineData("no roots")]
	[InlineData("outside")]
	[InlineData("relative")]
	[InlineData("the root")]
	[InlineData("a missing root")]
	[InlineData("a folder")]
	[InlineData("a missing folder")]
	[InlineData("a trailing separator")]
	[InlineData("an existing file")]
	[InlineData("a link that leads out")]
	public async Task ADownloadThatMayNotBeWritten_IsRefused_AndNothingIsSent(string fault)
	{
		using HttpStepsFiles files = new();
		string root = fault == "a missing root" ? Path.Combine(files.Base, "missing") : files.Root;
		string target = fault switch
		{
			"outside" => Path.Combine(files.Base, "report.txt"),
			"relative" => "report.txt",
			"the root" or "a missing root" => root,
			"a folder" => Directory.CreateDirectory(Path.Combine(root, "folder")).FullName,
			"a missing folder" => Path.Combine(root, "missing", "report.txt"),
			"a trailing separator" => Path.Combine(root, "report") + Path.DirectorySeparatorChar,
			_ => Path.Combine(root, "report.txt"),
		};
		if (fault == "an existing file")
		{
			await File.WriteAllTextAsync(target, "kept", Cancel).ConfigureAwait(true);
		}
		else if (fault == "a link that leads out")
		{
			HttpStepsFiles.Link(Path.Combine(root, "out"), files.Base);
			target = Path.Combine(root, "out", "report.txt");
		}

		string[] before = files.Entries;
		using HttpStepsHost host = new(options =>
		{
			if (fault != "no roots")
			{
				options.AllowedRoots.Add(root);
			}
		});

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(
			() => host.DownloadAsync(new HttpDownloadRequestV1("crm", "x", target), Cancel)).ConfigureAwait(true);

		// The message says why and names no path: the input already holds the one that was given, and a link target is nobody's to read.
		Assert.DoesNotContain(files.Base, failure.ToString(), StringComparison.Ordinal);
		Assert.Empty(host.Sent);
		Assert.Equal(before, files.Entries);
	}

	// The permissions of the replaced file are kept, so that a private file does not become readable by others.
	[Fact]
	public async Task ADownloadWithOverwrite_ReplacesTheFile_AndWidensNoPermission()
	{
		using HttpStepsFiles files = new();
		string target = Path.Combine(files.Root, "report.txt");
		await File.WriteAllTextAsync(target, "a much longer content than the new one", Cancel).ConfigureAwait(true);
		if (!OperatingSystem.IsWindows())
		{
			File.SetUnixFileMode(target, UnixFileMode.UserRead | UnixFileMode.UserWrite);
		}

		using HttpStepsHost host = new(options => options.AllowedRoots.Add(files.Root)) { Respond = static () => Answer(BODY) };

		await host.DownloadAsync(new HttpDownloadRequestV1("crm", "x", target) { Overwrite = true }, Cancel).ConfigureAwait(true);

		Assert.Equal(BODY, await File.ReadAllTextAsync(target, Cancel).ConfigureAwait(true));
		if (!OperatingSystem.IsWindows())
		{
			Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(target));
		}
	}

	[Theory]
	[InlineData(HttpStatusCode.Unauthorized, ConnectionFailureReason.Unauthorized)]
	[InlineData(HttpStatusCode.NotFound, ConnectionFailureReason.Rejected)]
	[InlineData(HttpStatusCode.Found, ConnectionFailureReason.Rejected)]
	[InlineData(HttpStatusCode.InternalServerError, ConnectionFailureReason.Rejected)]
	public async Task ADownloadThatIsAnsweredWithAnError_WritesNothing(HttpStatusCode status, ConnectionFailureReason reason)
	{
		using HttpStepsFiles files = new();
		string target = Path.Combine(files.Root, "report.txt");
		await File.WriteAllTextAsync(target, "kept", Cancel).ConfigureAwait(true);
		using HttpStepsHost host = new(options => options.AllowedRoots.Add(files.Root)) { Respond = () => Answer("error text", status) };

		ConnectionException failure = await HttpStepsHost.FailsWithAsync<ConnectionException>(
			() => host.DownloadAsync(new HttpDownloadRequestV1("crm", "x", target) { Overwrite = true }, Cancel)).ConfigureAwait(true);

		Assert.Equal(reason, failure.Reason);
		Assert.Equal((int)status, failure.StatusCode);
		Assert.Equal("kept", await File.ReadAllTextAsync(target, Cancel).ConfigureAwait(true));
		Assert.Equal([files.Root, target], files.Entries);
	}

	// The connection bounds a download, with the length the service names and without one, and a request can lower the bound.
	[Theory]
	[InlineData(true, null)]
	[InlineData(false, null)]
	[InlineData(true, 8)]
	[InlineData(false, 8)]
	public async Task ADownloadLargerThanTheLimit_Fails_AndLeavesTheFileAsItWas(bool named, int? lowered)
	{
		using HttpStepsFiles files = new();
		string target = Path.Combine(files.Root, "report.txt");
		await File.WriteAllTextAsync(target, "kept", Cancel).ConfigureAwait(true);
		string body = new('a', 20_000);
		string response = named
			? HttpStepsServer.Response("200 OK", "text/plain", body)
			: "HTTP/1.1 200 OK\r\nContent-Type: text/plain\r\nConnection: close\r\n\r\n" + body;
		using HttpStepsServer server = new(response);
		await using ServiceProvider services = HttpStepsPipeline.Create(
			server.Address, options => options.AllowedRoots.Add(files.Root), settings: [("MaxResponseBytes", lowered is null ? "1000" : "100000")]);

		ConnectionException failure = await HttpStepsHost.FailsWithAsync<ConnectionException>(
			() => HttpStepsPipeline.DownloadAsync(
				services, new HttpDownloadRequestV1("crm", "x", target) { Overwrite = true, MaxResponseBytes = lowered }, Cancel)).ConfigureAwait(true);

		Assert.Equal(ConnectionFailureReason.ResponseTooLarge, failure.Reason);
		Assert.Equal("kept", await File.ReadAllTextAsync(target, Cancel).ConfigureAwait(true));
		Assert.Equal([files.Root, target], files.Entries);
	}

	[Theory]
	[InlineData("HTTP/1.1 200 OK\r\nContent-Length: 100\r\nConnection: close\r\n\r\nshort")]
	[InlineData("HTTP/1.1 200 OK\r\nTransfer-Encoding: chunked\r\nConnection: close\r\n\r\n5\r\nshort\r\n")]
	public async Task ADownloadThatEndsEarly_Fails_AndLeavesNoFile(string response)
	{
		using HttpStepsFiles files = new();
		using HttpStepsServer server = new(response);
		await using ServiceProvider services = HttpStepsPipeline.Create(server.Address, options => options.AllowedRoots.Add(files.Root));

		ConnectionException failure = await HttpStepsHost.FailsWithAsync<ConnectionException>(
			() => HttpStepsPipeline.DownloadAsync(services, new HttpDownloadRequestV1("crm", "x", Path.Combine(files.Root, "report.txt")), Cancel)).ConfigureAwait(true);

		Assert.Equal(ConnectionFailureReason.Unreachable, failure.Reason);
		Assert.Equal([files.Root], files.Entries);
	}

	// The time limit of the connection ends with the headers for a streamed body, so the step limits the reading itself.
	[Fact]
	public async Task ADownloadWhoseBodyStalls_TimesOut_AndLeavesNoFile()
	{
		using HttpStepsFiles files = new();
		using HttpStepsHost host = new(options => options.AllowedRoots.Add(files.Root)) { Respond = static () => Stalled() };

		ConnectionException failure = await HttpStepsHost.FailsWithAsync<ConnectionException>(
			() => host.DownloadAsync(
				new HttpDownloadRequestV1("crm", "x", Path.Combine(files.Root, "report.txt")) { Timeout = TimeSpan.FromMilliseconds(100) }, Cancel)).ConfigureAwait(true);

		Assert.Equal(ConnectionFailureReason.Timeout, failure.Reason);
		Assert.Equal([files.Root], files.Entries);
	}

	[Fact]
	public async Task ACancelledDownload_IsNotAFailure_AndLeavesNoFile()
	{
		using HttpStepsFiles files = new();
		using HttpStepsHost host = new(options => options.AllowedRoots.Add(files.Root)) { Respond = static () => Stalled() };
		using CancellationTokenSource source = CancellationTokenSource.CreateLinkedTokenSource(Cancel);
		source.CancelAfter(TimeSpan.FromMilliseconds(100));

		await Assert.ThrowsAnyAsync<OperationCanceledException>(
			() => host.DownloadAsync(new HttpDownloadRequestV1("crm", "x", Path.Combine(files.Root, "report.txt")), source.Token)).ConfigureAwait(true);

		Assert.Equal([files.Root], files.Entries);
	}

	// The path is resolved again inside the write: a folder that became a link while the service answered gets no content.
	[Fact]
	public async Task ADownloadWhoseFolderBecameALink_WritesNothingThroughIt()
	{
		using HttpStepsFiles files = new();
		string folder = Directory.CreateDirectory(Path.Combine(files.Root, "folder")).FullName;
		string outside = Directory.CreateDirectory(Path.Combine(files.Base, "outside")).FullName;
		using HttpStepsHost host = new(options => options.AllowedRoots.Add(files.Root))
		{
			Respond = () =>
			{
				Directory.Delete(folder);
				HttpStepsFiles.Link(folder, outside);
				return Answer(BODY);
			},
		};

		await Assert.ThrowsAsync<StepFailureException>(
			() => host.DownloadAsync(new HttpDownloadRequestV1("crm", "x", Path.Combine(folder, "report.txt")), Cancel)).ConfigureAwait(true);

		Assert.Empty(Directory.GetFileSystemEntries(outside));
	}

	[Fact]
	public async Task ADownloadThroughAGuardedConnection_IsRefused_AndNothingIsSent()
	{
		using HttpStepsFiles files = new();
		using HttpStepsServer server = new(HttpStepsServer.Response("200 OK", "text/plain", BODY));
		await using ServiceProvider services = HttpStepsPipeline.Create(
			server.Address,
			options => options.AllowedRoots.Add(files.Root),
			static collection => collection.AddSingleton(new GuardedConnectionType("http", ["Other/"])));

		ConnectionException failure = await HttpStepsHost.FailsWithAsync<ConnectionException>(
			() => HttpStepsPipeline.DownloadAsync(services, new HttpDownloadRequestV1("crm", "x", Path.Combine(files.Root, "report.txt")), Cancel)).ConfigureAwait(true);

		Assert.Equal(ConnectionFailureReason.StepNotAllowed, failure.Reason);
		Assert.Equal(0, server.Requests);
		Assert.Equal([files.Root], files.Entries);
	}

	[Theory]
	[InlineData("../x", null, null)]
	[InlineData("x", "Authorization", null)]
	[InlineData("x", null, 0)]
	public async Task ADownloadRequestThatCannotBeSent_IsRefused_AndNothingIsSent(string path, string? header, int? bytes)
	{
		using HttpStepsFiles files = new();
		using HttpStepsHost host = new(options => options.AllowedRoots.Add(files.Root));
		HttpDownloadRequestV1 request = new("crm", path, Path.Combine(files.Root, "report.txt"), Headers: header is null ? null : new Dictionary<string, string> { [header] = "x" })
		{
			MaxResponseBytes = bytes,
		};

		await Assert.ThrowsAsync<StepFailureException>(() => host.DownloadAsync(request, Cancel)).ConfigureAwait(true);

		Assert.Empty(host.Sent);
		Assert.Equal([files.Root], files.Entries);
	}

	private static HttpResponseMessage Answer(string body, HttpStatusCode status = HttpStatusCode.OK)
	{
		ByteArrayContent content = new(Encoding.UTF8.GetBytes(body));
		content.Headers.ContentType = new MediaTypeHeaderValue("text/plain");
		HttpResponseMessage response = new(status) { Content = content };
		response.Headers.Add("X-Extra", "v");
		return response;
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The response owns the content, and the content the stream.")]
	private static HttpResponseMessage Stalled() => new(HttpStatusCode.OK) { Content = new StreamContent(new StalledStream()) };

	/// <summary>A body that gives a few bytes and then nothing until it is cancelled.</summary>
	private sealed class StalledStream : Stream
	{
		private bool _given;

		public override bool CanRead => true;

		public override bool CanSeek => false;

		public override bool CanWrite => false;

		public override long Length => throw new NotSupportedException();

		public override long Position
		{
			get => throw new NotSupportedException();
			set => throw new NotSupportedException();
		}

		public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
		{
			if (!_given)
			{
				_given = true;
				buffer.Span[0] = 1;
				return 1;
			}

			await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(false);
			return 0;
		}

		public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
			=> ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

		public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

		public override void Flush()
		{
		}

		public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

		public override void SetLength(long value) => throw new NotSupportedException();

		public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
	}
}
