// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

namespace GoldBull.Lode.Http;

/// <summary>
/// Tests of the content, of the client extensions and of what a response may do.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Design", "CA1062:Validate arguments of public methods", Justification = "The test runner supplies the arguments of a theory.")]
public sealed class ClientTests
{
	internal const string TEXT = "name:\"wheel\";shape:@Circle({r:2.5})";
	private static readonly Drawing _drawing = new("wheel", new Circle(2.5));
	private static readonly SampleContext _context = new();

	/// <summary>The content is the compact text with the Lode media type.</summary>
	[Fact]
	[Trait("Case", "TC-HTTP-001")]
	public async Task Content_ShouldBeCompactLode()
	{
		using LodeContent<Drawing> content = new(_drawing, _context);

		byte[] bytes = await content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken);

		Assert.Equal("application/vnd.goldbull.lode", content.Headers.ContentType?.ToString());
		Assert.Equal(Encoding.UTF8.GetBytes(TEXT), bytes);
		Assert.Equal(bytes.Length, content.Headers.ContentLength);
	}

	/// <summary>A get binds the response and asks for Lode.</summary>
	[Fact]
	[Trait("Case", "TC-HTTP-002")]
	public async Task Get_ShouldBindTheResponse()
	{
		using FakeHandler handler = new(() => FakeHandler.Answer(TEXT));
		using HttpClient client = handler.Client();

		Drawing drawing = await client.GetFromLodeAsync<Drawing>("shapes", _context, TestContext.Current.CancellationToken);

		Assert.Equal(_drawing, drawing);
		Assert.Contains("application/vnd.goldbull.lode", Assert.Single(handler.Requests).Accept, StringComparison.Ordinal);
	}

	/// <summary>A post sends the content.</summary>
	[Fact]
	[Trait("Case", "TC-HTTP-002")]
	public async Task Post_ShouldSendTheValue()
	{
		using FakeHandler handler = new(() => FakeHandler.Answer(TEXT));
		using HttpClient client = handler.Client();

		using HttpResponseMessage response = await client.PostAsLodeAsync("shapes", _drawing, _context, TestContext.Current.CancellationToken);

		Assert.Equal((TEXT, "application/vnd.goldbull.lode"), (handler.Requests[0].Body, handler.Requests[0].ContentType));
		Assert.Equal(_drawing, await response.ReadFromLodeAsync<Drawing>(_context, TestContext.Current.CancellationToken));
	}

	/// <summary>A failure status with problem details carries their diagnostics.</summary>
	[Fact]
	[Trait("Case", "TC-HTTP-003")]
	public async Task ProblemDetails_ShouldGiveDiagnostics()
	{
		const string PROBLEM = "{\"status\":400,\"diagnostics\":[{\"code\":\"GBLD0302\",\"severity\":\"Error\",\"message\":\"duplicate key name\",\"line\":2,\"column\":1,\"byteOffset\":9,\"path\":\"a\"},7,{\"code\":5}]}";

		LodeHttpException exception = await FailsAsync(() => FakeHandler.Answer(PROBLEM, "application/problem+json", HttpStatusCode.BadRequest));

		Assert.Equal(HttpStatusCode.BadRequest, exception.StatusCode);
		LodeDiagnostic diagnostic = Assert.Single(exception.Diagnostics);
		Assert.Equal(("GBLD0302", LodeDiagnosticSeverity.Error, "duplicate key name", 2, 1, 9, "a"), (diagnostic.Code, diagnostic.Severity, diagnostic.Message, diagnostic.Line, diagnostic.Column, diagnostic.ByteOffset, diagnostic.Path));
	}

	/// <summary>A failure status without problem details, or with a body that is none, carries no diagnostics.</summary>
	[Theory]
	[Trait("Case", "TC-HTTP-004")]
	[InlineData("<p>bad gateway</p>", "text/html", HttpStatusCode.BadGateway)]
	[InlineData("not json", "application/problem+json", HttpStatusCode.BadRequest)]
	[InlineData("[1]", "application/problem+json", HttpStatusCode.BadRequest)]
	[InlineData("{\"diagnostics\":1}", "application/problem+json", HttpStatusCode.BadRequest)]
	public async Task OtherFailureBody_ShouldGiveNoDiagnostics(string body, string contentType, HttpStatusCode status)
	{
		LodeHttpException exception = await FailsAsync(() => FakeHandler.Answer(body, contentType, status));

		Assert.Equal(status, exception.StatusCode);
		Assert.Empty(exception.Diagnostics);
	}

	/// <summary>A problem body larger than the limit is read no further than that.</summary>
	[Fact]
	[Trait("Case", "TC-HTTP-004")]
	public async Task LargeProblemBody_ShouldStopAtTheLimit()
	{
		await using EndlessStream stream = new();

		LodeHttpException exception = await FailsAsync(() => FakeHandler.Answer(new StreamContent(stream), "application/problem+json", HttpStatusCode.InternalServerError));

		Assert.Empty(exception.Diagnostics);
		Assert.Equal(16777217, stream.BytesRead);
	}

	/// <summary>A body that cannot be read or bound carries the diagnostics.</summary>
	[Theory]
	[Trait("Case", "TC-HTTP-005")]
	[Trait("Case", "TC-HTTP-006")]
	[InlineData("name:\"a\";name:\"b\"", "GBLD0302")]
	[InlineData("name:\"a\";shape:@Square({a:1})", "GBLD0306")]
	[InlineData("name:(1);shape:@Circle({r:1})", "GBLD0301")]
	public async Task BadBody_ShouldGiveDiagnostics(string body, string code)
	{
		LodeHttpException exception = await FailsAsync(() => FakeHandler.Answer(body));

		Assert.Equal(HttpStatusCode.OK, exception.StatusCode);
		Assert.Equal(code, exception.Diagnostics[0].Code);
	}

	/// <summary>A schema directive is ignored, and nothing else is requested.</summary>
	[Fact]
	[Trait("Case", "TC-HTTP-006")]
	public async Task SchemaDirective_ShouldBeIgnored()
	{
		using FakeHandler handler = new(() => FakeHandler.Answer("%schema \"https://x/y\"\n" + TEXT));
		using HttpClient client = handler.Client();

		Assert.Equal(_drawing, await client.GetFromLodeAsync<Drawing>("shapes", _context, TestContext.Current.CancellationToken));
		Assert.Single(handler.Requests);
	}

	/// <summary>A body that expands past the limit, or never ends, stops at the limit whatever its length is said to be.</summary>
	[Fact]
	[Trait("Case", "TC-HTTP-007")]
	public async Task ExpandingBody_ShouldStopAtTheLimit()
	{
		string text = "v: 1" + new string(' ', 16777216);

		LodeHttpException exception = await FailsAsync(() => FakeHandler.Answer(FakeHandler.Gzipped(text)));

		Assert.Equal("GBLD0010", Assert.Single(exception.Diagnostics).Code);
	}

	/// <summary>An endless body with a short Content-Length stops at the limit of the context.</summary>
	[Fact]
	[Trait("Case", "TC-HTTP-007")]
	public async Task EndlessBody_ShouldStopAtTheLimit()
	{
		await using EndlessStream stream = new();
		SampleContext context = new(new LodeSerializerOptions { Limits = new LodeLimits { MaxDocumentBytes = 100 } });
		using FakeHandler handler = new(() =>
		{
			StreamContent content = new(stream);
			content.Headers.ContentLength = 10;
			return FakeHandler.Answer(content);
		});
		using HttpClient client = handler.Client();

		LodeHttpException exception = await Assert.ThrowsAsync<LodeHttpException>(() => client.GetFromLodeAsync<Number>("n", context, TestContext.Current.CancellationToken));

		Assert.Equal("GBLD0010", Assert.Single(exception.Diagnostics).Code);
		Assert.Equal(101, stream.BytesRead);
	}

	/// <summary>A response of another type, or of another charset, is not read as Lode.</summary>
	[Theory]
	[Trait("Case", "TC-HTTP-008")]
	[InlineData("application/json")]
	[InlineData("text/plain")]
	[InlineData("application/vnd.goldbull.lode; charset=iso-8859-1")]
	[InlineData("")]
	public async Task OtherContentType_ShouldNotBeRead(string contentType)
	{
		LodeHttpException exception = await FailsAsync(() => FakeHandler.Answer(TEXT, contentType));

		Assert.Empty(exception.Diagnostics);
	}

	/// <summary>A token cancelled during the read of the body cancels the call.</summary>
	[Fact]
	[Trait("Case", "TC-HTTP-009")]
	public async Task Cancellation_ShouldStopTheRead()
	{
		using CancellationTokenSource source = new();
		await using EndlessStream stream = new(source.Cancel);
		using FakeHandler handler = new(() => FakeHandler.Answer(new StreamContent(stream)));
		using HttpClient client = handler.Client();

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.GetFromLodeAsync<Number>("n", _context, source.Token));
	}

	/// <summary>The timeout of the client covers the read of the body.</summary>
	[Fact]
	[Trait("Case", "TC-HTTP-009")]
	public async Task ClientTimeout_ShouldCoverTheBody()
	{
		await using EndlessStream stream = new(() => Thread.Sleep(20));
		using FakeHandler handler = new(() => FakeHandler.Answer(new StreamContent(stream)));
		using HttpClient client = handler.Client();
		client.Timeout = TimeSpan.FromMilliseconds(200);

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.GetFromLodeAsync<Number>("n", _context, TestContext.Current.CancellationToken));
	}

	/// <summary>A schema directive of a response is reported as ignored, as that of a request is.</summary>
	[Fact]
	[Trait("Case", "TC-HTTP-006")]
	public async Task SchemaDirective_ShouldBeWarnedOf()
	{
		using HttpResponseMessage response = FakeHandler.Answer("%schema \"https://x/y\"\n" + TEXT);

		LodeDeserializeResult<Drawing> read = await response.ReadLodeResultAsync<Drawing>(_context, TestContext.Current.CancellationToken);

		Assert.Equal(_drawing, read.Value);
		LodeDiagnostic warning = Assert.Single(read.Diagnostics);
		Assert.Equal(("GBLD0515", LodeDiagnosticSeverity.Warning, 1, 1), (warning.Code, warning.Severity, warning.Line, warning.Column));
	}

	/// <summary>The message of a failure names its error, not a warning before it.</summary>
	[Theory]
	[Trait("Case", "TC-HTTP-005")]
	[InlineData("name:\"a\";name:\"b\"", "GBLD0302")]
	[InlineData("name:\"a\";shape:@Square({a:1})", "GBLD0306")]
	public async Task FailureAfterAWarning_ShouldNameTheError(string body, string code)
	{
		LodeHttpException exception = await FailsAsync(() => FakeHandler.Answer("%schema \"https://x/y\"\n" + body));

		Assert.Equal($"The response could not be read: {code}.", exception.Message);
		Assert.Equal(["GBLD0515", code], exception.Diagnostics.Select(d => d.Code));
	}

	/// <summary>A body that breaks off is a failed response, whatever its status.</summary>
	[Theory]
	[Trait("Case", "TC-HTTP-005")]
	[InlineData("application/vnd.goldbull.lode", HttpStatusCode.OK)]
	[InlineData("application/problem+json", HttpStatusCode.BadRequest)]
	public async Task BrokenBody_ShouldBeALodeFailure(string contentType, HttpStatusCode status)
	{
		LodeHttpException exception = await FailsAsync(() => FakeHandler.Answer(new StreamContent(new EndlessStream(() => throw new IOException("reset"))), contentType, status));

		Assert.Equal(status, exception.StatusCode);
		Assert.IsType<IOException>(exception.InnerException);
	}

	private static async Task<LodeHttpException> FailsAsync(Func<HttpResponseMessage> answer)
	{
		using FakeHandler handler = new(answer);
		using HttpClient client = handler.Client();
		return await Assert.ThrowsAsync<LodeHttpException>(() => client.GetFromLodeAsync<Drawing>("shapes", _context, TestContext.Current.CancellationToken));
	}
}
