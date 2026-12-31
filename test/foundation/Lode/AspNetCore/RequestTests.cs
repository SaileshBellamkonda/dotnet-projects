// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

namespace GoldBull.Lode.AspNetCore;

/// <summary>
/// Tests of the binding of request bodies.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Design", "CA1062:Validate arguments of public methods", Justification = "The test runner supplies the arguments of a theory.")]
public sealed class RequestTests
{
	private const string DRAWING = "name:\"wheel\";shape:@Circle({r:2.5})";

	/// <summary>The handler receives the bound body, whatever accepted content type names it.</summary>
	[Theory]
	[Trait("Case", "TC-ASPNET-001")]
	[Trait("Case", "TC-ASPNET-002")]
	[InlineData("application/vnd.goldbull.lode")]
	[InlineData("application/vnd.goldbull.lode; charset=UTF-8")]
	[InlineData("application/vnd.goldbull.lode; profile=data")]
	[InlineData("application/x+lode")]
	public async Task Body_ShouldBeBound(string contentType)
	{
		await using TestApp app = await TestApp.StartAsync();

		using HttpResponseMessage response = await app.PostAsync("/drawings", DRAWING, contentType);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Equal(new Drawing("wheel", new Circle(2.5)), Assert.Single(app.Received));
	}

	/// <summary>A missing or wrong content type, or a parameter the endpoint refuses, is 415.</summary>
	[Theory]
	[Trait("Case", "TC-ASPNET-003")]
	[InlineData(null)]
	[InlineData("application/json")]
	[InlineData("application/vnd.goldbull.lode; charset=iso-8859-1")]
	[InlineData("application/vnd.goldbull.lode; profile=full")]
	[InlineData("application/vnd.goldbull.lode; profile=other")]
	public async Task OtherContentType_ShouldBeRefused(string? contentType)
	{
		await using TestApp app = await TestApp.StartAsync();

		using HttpResponseMessage response = await app.PostAsync("/drawings", DRAWING, contentType);

		await AssertProblemAsync(response, HttpStatusCode.UnsupportedMediaType);
		Assert.Empty(app.Received);
	}

	/// <summary>The profile of the endpoint decides how the body is read, and the directive does not widen it.</summary>
	[Theory]
	[Trait("Case", "TC-ASPNET-004")]
	[InlineData("/full", "%profile data\na: (1)")]
	[InlineData("/drawings", "%profile full\nname:\"w\";shape:@Circle({r:1})")]
	public async Task ProfileDirective_ShouldNotWidenTheEndpoint(string path, string body)
	{
		await using TestApp app = await TestApp.StartAsync();

		using HttpResponseMessage response = await app.PostAsync(path, body);

		Assert.Contains("\"code\":\"GBLD0301\"", await AssertProblemAsync(response, HttpStatusCode.BadRequest), StringComparison.Ordinal);
		Assert.Empty(app.Received);
	}

	/// <summary>A full endpoint evaluates the body.</summary>
	[Theory]
	[Trait("Case", "TC-ASPNET-004")]
	[InlineData("a: (1)", "application/vnd.goldbull.lode")]
	[InlineData("%profile full\na: (0 + 1)", "application/vnd.goldbull.lode; profile=full")]
	public async Task FullEndpoint_ShouldEvaluate(string body, string contentType)
	{
		await using TestApp app = await TestApp.StartAsync();

		using HttpResponseMessage response = await app.PostAsync("/full", body, contentType);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Equal(new Number(1), Assert.Single(app.Received));
	}

	/// <summary>A request body gets no host function and no import.</summary>
	[Theory]
	[Trait("Case", "TC-ASPNET-005")]
	[InlineData("a: (host.env(\"PATH\"))", "GBLD0405")]
	[InlineData("import \"x\" as y\na: 1", "GBLD0410")]
	public async Task HostFunctionsAndImports_ShouldBeRefused(string body, string code)
	{
		await using TestApp app = await TestApp.StartAsync();

		using HttpResponseMessage response = await app.PostAsync("/full", body);

		Assert.Contains($"\"code\":\"{code}\"", await AssertProblemAsync(response, HttpStatusCode.BadRequest), StringComparison.Ordinal);
		Assert.Empty(app.Received);
	}

	/// <summary>A schema directive is ignored with a warning.</summary>
	[Theory]
	[Trait("Case", "TC-ASPNET-006")]
	[InlineData("/drawings", "name:\"wheel\";shape:@Circle({r:2.5})")]
	[InlineData("/full", "a: (1)")]
	public async Task SchemaDirective_ShouldBeIgnoredWithAWarning(string path, string body)
	{
		await using TestApp app = await TestApp.StartAsync();

		using HttpResponseMessage response = await app.PostAsync(path, "%schema \"https://attacker.example/s.lode\"\n" + body);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		LodeDiagnostic warning = Assert.IsType<LodeDiagnostic>(app.Received[1]);
		Assert.Equal(("GBLD0515", LodeDiagnosticSeverity.Warning, 1, 1), (warning.Code, warning.Severity, warning.Line, warning.Column));
		Assert.Equal(2, app.Received.Count);
	}

	/// <summary>A body of the largest size is read.</summary>
	[Fact]
	[Trait("Case", "TC-ASPNET-007")]
	public async Task BodyOfTheLargestSize_ShouldBeRead()
	{
		await using TestApp app = await TestApp.StartAsync();

		using HttpResponseMessage response = await app.PostAsync("/drawings", Padded(DRAWING, 1048576));

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
	}

	/// <summary>One byte more is 413, and the diagnostic names no position, as there is none.</summary>
	[Fact]
	[Trait("Case", "TC-ASPNET-007")]
	public async Task BodyOverTheLargestSize_ShouldBeRefusedWithoutAPosition()
	{
		await using TestApp app = await TestApp.StartAsync();

		using HttpResponseMessage response = await app.PostAsync("/drawings", Padded(DRAWING, 1048577));

		string body = await AssertProblemAsync(response, HttpStatusCode.RequestEntityTooLarge);
		Assert.Contains("\"code\":\"GBLD0010\"", body, StringComparison.Ordinal);
		Assert.DoesNotContain("\"line\"", body, StringComparison.Ordinal);
		Assert.DoesNotContain("\"column\"", body, StringComparison.Ordinal);
		Assert.DoesNotContain("\"byteOffset\"", body, StringComparison.Ordinal);
	}

	/// <summary>A body without a length that never ends is read no further than one byte past the cap.</summary>
	[Fact]
	[Trait("Case", "TC-ASPNET-007")]
	public async Task EndlessBody_ShouldStopAtTheCap()
	{
		ServiceCollection services = new();
		services.AddLogging();
		services.AddLode(new SampleContext());
		await using ServiceProvider provider = services.BuildServiceProvider();
		using EndlessStream stream = new();
		DefaultHttpContext context = new() { RequestServices = provider };
		context.Request.ContentType = TestApp.LODE;
		context.Request.Body = stream;

		// The binding does not use the parameter.
		LodeBody<Drawing>? body = await LodeBody<Drawing>.BindAsync(context, null!);

		Assert.NotNull(body);
		Assert.Throws<InvalidOperationException>(() => body.Value);
		Assert.Equal("GBLD0010", Assert.Single(body.Diagnostics).Code);
		Assert.InRange(stream.BytesRead, 1048577, 1048577);
	}

	/// <summary>The limit of values is that of a request.</summary>
	[Fact]
	[Trait("Case", "TC-ASPNET-008")]
	public async Task MoreValuesThanARequestMayHold_ShouldBeRefused()
		=> await AssertRefusedAsync("/numbers", Values(100001), HttpStatusCode.BadRequest, "GBLD0012");

	/// <summary>The limit of nesting levels applies to a request.</summary>
	[Fact]
	[Trait("Case", "TC-ASPNET-008")]
	public async Task DeeperNesting_ShouldBeRefused()
		=> await AssertRefusedAsync("/numbers", $"a: {new string('[', 65)}{new string(']', 65)}", HttpStatusCode.BadRequest, "GBLD0011");

	/// <summary>An endpoint that sets other limits keeps the size and value caps of a request.</summary>
	[Theory]
	[Trait("Case", "TC-ASPNET-009")]
	[InlineData(100001, 0, HttpStatusCode.BadRequest, "GBLD0012")]
	[InlineData(1, 1048577, HttpStatusCode.RequestEntityTooLarge, "GBLD0010")]
	public async Task HigherLimits_ShouldBeLoweredToThoseOfARequest(int values, int size, HttpStatusCode status, string code)
		=> await AssertRefusedAsync("/fewer", Padded(Values(values), size), status, code);

	/// <summary>A program that asks for larger requests gets them.</summary>
	[Theory]
	[Trait("Case", "TC-ASPNET-009")]
	[InlineData(100001, 0)]
	[InlineData(1, 1048577)]
	public async Task LargerRequests_ShouldBeReadWhenAskedFor(int values, int size)
	{
		await using TestApp app = await TestApp.StartAsync();

		using HttpResponseMessage response = await app.PostAsync("/larger", Padded(Values(values), size));

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
	}

	/// <summary>A limit of one endpoint applies to that endpoint only.</summary>
	[Fact]
	[Trait("Case", "TC-ASPNET-009")]
	public async Task EndpointLimit_ShouldApplyToTheEndpointOnly()
	{
		await using TestApp app = await TestApp.StartAsync();
		string body = "a: 1" + new string(' ', 28);

		using HttpResponseMessage small = await app.PostAsync("/small", body);
		using HttpResponseMessage other = await app.PostAsync("/full", body);

		Assert.Equal(HttpStatusCode.RequestEntityTooLarge, small.StatusCode);
		Assert.Equal(HttpStatusCode.OK, other.StatusCode);
	}

	private static string Padded(string document, int size)
		=> document.PadRight(size);

	private static string Values(int count)
		=> $"a: [{string.Join(",", Enumerable.Repeat("1", count))}]";

	private static async Task AssertRefusedAsync(string path, string document, HttpStatusCode status, string code)
	{
		await using TestApp app = await TestApp.StartAsync();

		using HttpResponseMessage response = await app.PostAsync(path, document);

		Assert.Contains(code, await AssertProblemAsync(response, status), StringComparison.Ordinal);
		Assert.Empty(app.Received);
	}

	internal static async Task<string> AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status)
	{
		string body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
		Assert.Equal(status, response.StatusCode);
		Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
		Assert.Contains($"\"status\":{(int)status}", body, StringComparison.Ordinal);
		return body;
	}

	private sealed class EndlessStream : Stream
	{
		public long BytesRead { get; private set; }

		public override bool CanRead => true;

		public override bool CanSeek => false;

		public override bool CanWrite => false;

		public override long Length => throw new NotSupportedException();

		public override long Position
		{
			get => throw new NotSupportedException();
			set => throw new NotSupportedException();
		}

		public override int Read(byte[] buffer, int offset, int count)
		{
			buffer.AsSpan(offset, count).Fill((byte)' ');
			BytesRead += count;
			return count;
		}

		public override void Flush()
		{
		}

		public override long Seek(long offset, SeekOrigin origin)
			=> throw new NotSupportedException();

		public override void SetLength(long value)
			=> throw new NotSupportedException();

		public override void Write(byte[] buffer, int offset, int count)
			=> throw new NotSupportedException();
	}
}
