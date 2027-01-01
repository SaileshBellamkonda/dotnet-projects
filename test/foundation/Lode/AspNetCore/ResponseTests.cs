// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

using Microsoft.AspNetCore.Mvc;

namespace GoldBull.Lode.AspNetCore;

/// <summary>
/// Tests of the results, of negotiation and of problem details.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Design", "CA1062:Validate arguments of public methods", Justification = "The test runner supplies the arguments of a theory.")]
public sealed class ResponseTests
{
	/// <summary>A result is the compact form with the Lode media type.</summary>
	[Fact]
	[Trait("Case", "TC-ASPNET-010")]
	public async Task Result_ShouldBeCompactLode()
	{
		await using TestApp app = await TestApp.StartAsync();

		using HttpResponseMessage response = await app.SendAsync(HttpMethod.Get, "/drawing");

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Equal(TestApp.LODE, response.Content.Headers.ContentType?.ToString());
		Assert.Equal("name:\"wheel\";shape:@Circle({r:2.5})", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
	}

	/// <summary>A result is written when the Accept header allows a Lode type, and is 406 otherwise.</summary>
	[Theory]
	[Trait("Case", "TC-ASPNET-011")]
	[InlineData("application/vnd.goldbull.lode", HttpStatusCode.OK)]
	[InlineData("application/*", HttpStatusCode.OK)]
	[InlineData("*/*", HttpStatusCode.OK)]
	[InlineData("text/html, */*;q=0.1", HttpStatusCode.OK)]
	[InlineData("application/shapes+lode", HttpStatusCode.OK)]
	[InlineData("application/json", HttpStatusCode.NotAcceptable)]
	[InlineData("application/vnd.goldbull.lode;q=0", HttpStatusCode.NotAcceptable)]
	[InlineData("application/vnd.goldbull.lode;q=0, */*", HttpStatusCode.NotAcceptable)]
	[InlineData("application/other+lode", HttpStatusCode.NotAcceptable)]
	public async Task Accept_ShouldBeNegotiated(string accept, HttpStatusCode status)
	{
		await using TestApp app = await TestApp.StartAsync(o => o.MediaTypes.Add("application/shapes+lode"));

		using HttpResponseMessage response = await app.SendAsync(HttpMethod.Get, "/drawing", accept: accept);

		Assert.Equal(status, response.StatusCode);
	}

	/// <summary>A read error is problem details with one diagnostic and no excerpt.</summary>
	[Fact]
	[Trait("Case", "TC-ASPNET-012")]
	public async Task ReadError_ShouldBeProblemDetails()
	{
		await using TestApp app = await TestApp.StartAsync();

		using HttpResponseMessage response = await app.PostAsync("/drawings", "name:\"a\"\nname:\"b\"");

		Assert.Equal(
			"{\"type\":\"about:blank\",\"title\":\"Bad Request\",\"status\":400,\"diagnostics\":[{\"code\":\"GBLD0302\",\"severity\":\"Error\",\"message\":\"duplicate key name\",\"line\":2,\"column\":1,\"byteOffset\":9}]}",
			await RequestTests.AssertProblemAsync(response, HttpStatusCode.BadRequest));
	}

	/// <summary>A binding error carries its path.</summary>
	[Fact]
	[Trait("Case", "TC-ASPNET-013")]
	public async Task BindingError_ShouldHaveAPath()
	{
		await using TestApp app = await TestApp.StartAsync();

		using HttpResponseMessage response = await app.PostAsync("/drawings", "name:\"w\";shape:@Triangle({a:1})");

		string body = await RequestTests.AssertProblemAsync(response, HttpStatusCode.BadRequest);
		Assert.Contains("\"code\":\"GBLD0306\"", body, StringComparison.Ordinal);
		Assert.Contains("\"path\":\"shape\"", body, StringComparison.Ordinal);
		Assert.Empty(app.Received);
	}

	/// <summary>The excerpt is there when the program asks for it.</summary>
	[Fact]
	[Trait("Case", "TC-ASPNET-014")]
	public async Task Excerpt_ShouldBeIncludedOnRequest()
	{
		await using TestApp app = await TestApp.StartAsync(o => o.IncludeDiagnosticExcerpts = true);

		using HttpResponseMessage response = await app.PostAsync("/drawings", "name:\"a\"\nname:\"b\"");

		Assert.Contains("\"excerpt\":\"name:\\u0022b\\u0022\"", await RequestTests.AssertProblemAsync(response, HttpStatusCode.BadRequest), StringComparison.Ordinal);
	}

	/// <summary>A diagnostic of another document, or one that can name internal addresses, is logged and not sent.</summary>
	[Theory]
	[Trait("Case", "TC-ASPNET-015")]
	[InlineData("GBLD0511", "https://internal.example/s.lode")]
	[InlineData("GBLD0025", null)]
	[InlineData("GBLD0302", "schema.lode")]
	public async Task ServerFault_ShouldOnlyBeLogged(string code, string? source)
	{
		LodeDiagnostic fault = new(code, LodeDiagnosticSeverity.Error, "secret https://internal.example", 1, 1, 0, string.Empty, Source: source);
		await using TestApp app = await TestApp.StartAsync(map: (web, _) => web.MapGet("/fault", () => LodeProblemDetails.FromDiagnostics([fault])));

		using HttpResponseMessage response = await app.SendAsync(HttpMethod.Get, "/fault");

		string body = await RequestTests.AssertProblemAsync(response, HttpStatusCode.InternalServerError);
		Assert.DoesNotContain("diagnostics", body, StringComparison.Ordinal);
		Assert.DoesNotContain("secret", body, StringComparison.Ordinal);
		Assert.Contains(app.Logged, line => line.Contains(code, StringComparison.Ordinal) && line.Contains("secret", StringComparison.Ordinal));
	}

	/// <summary>The formatters read and write Lode for controllers.</summary>
	[Theory]
	[Trait("Case", "TC-ASPNET-016")]
	[InlineData("name:\"wheel\";shape:@Circle({r:2.5})", "application/vnd.goldbull.lode", "application/vnd.goldbull.lode", HttpStatusCode.OK, "name:\"wheel\";shape:@Circle({r:2.5})")]
	[InlineData("name:\"a\"\nname:\"b\"", "application/vnd.goldbull.lode", null, HttpStatusCode.BadRequest, "GBLD0302")]
	[InlineData("name:\"wheel\";shape:@Circle({r:2.5})", "application/vnd.goldbull.lode", "text/plain", HttpStatusCode.NotAcceptable, "")]
	[InlineData("a: 1", "application/vnd.goldbull.lode; profile=full", null, HttpStatusCode.UnsupportedMediaType, "")]
	public async Task Formatters_ShouldFollowTheRules(string body, string contentType, string? accept, HttpStatusCode status, string contains)
	{
		WebApplicationBuilder builder = WebApplication.CreateBuilder();
		builder.WebHost.UseTestServer();
		builder.Services.AddLode(new SampleContext());
		builder.Services.AddControllers(o =>
		{
			o.InputFormatters.Insert(0, new LodeInputFormatter());
			o.OutputFormatters.Insert(0, new LodeOutputFormatter());
			o.ReturnHttpNotAcceptable = true;
		}).AddApplicationPart(typeof(ShapesController).Assembly);
		await using WebApplication app = builder.Build();
		app.MapControllers();
		await app.StartAsync(TestContext.Current.CancellationToken);
		using HttpClient client = app.GetTestClient();
		using HttpRequestMessage request = ShapeRequest(body, contentType, accept);
		using HttpResponseMessage response = await client.SendAsync(request, TestContext.Current.CancellationToken);

		Assert.Equal(status, response.StatusCode);
		Assert.Contains(contains, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
	}

	private static HttpRequestMessage ShapeRequest(string body, string contentType, string? accept)
	{
		HttpRequestMessage request = new(HttpMethod.Post, "/shapes") { Content = TestApp.Content(Encoding.UTF8.GetBytes(body), contentType) };
		if (accept is not null)
		{
			request.Headers.TryAddWithoutValidation("Accept", accept);
		}

		return request;
	}
}
