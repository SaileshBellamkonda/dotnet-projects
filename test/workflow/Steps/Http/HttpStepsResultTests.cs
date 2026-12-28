// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Http.Headers;
using System.Text;

using GoldBull.Workflow.Steps.Testing;

using Microsoft.Extensions.Options;

namespace GoldBull.Workflow.Steps.Http;

/// <summary>Covers the result of <c>Http/Send</c>, its registration and its marks.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class HttpStepsResultTests
{
	private static CancellationToken Cancel => TestContext.Current.CancellationToken;

	[Fact]
	public async Task AJsonAnswer_IsParsed_AndAnotherIsText()
	{
		using HttpStepsHost host = new() { Respond = static () => Answer("""{"a":[1,true,null,"b"]}""", "application/problem+json") };
		HttpResultV1 json = await host.SendAsync(new HttpSendRequestV1("crm", "GET", "x"), Cancel).ConfigureAwait(true);

		host.Respond = static () => Answer("""{"a":1}""", "text/plain");
		HttpResultV1 text = await host.SendAsync(new HttpSendRequestV1("crm", "GET", "x"), Cancel).ConfigureAwait(true);

		host.Respond = static () => Answer("not json", "application/json");
		HttpResultV1 broken = await host.SendAsync(new HttpSendRequestV1("crm", "GET", "x"), Cancel).ConfigureAwait(true);

		Assert.Equal(200, json.StatusCode);
		Assert.Equal("""{"a":[1,true,null,"b"]}""", json.Json!.ToJsonString());
		Assert.Null(json.Text);
		Assert.StartsWith("application/problem+json", json.ContentType, StringComparison.Ordinal);
		Assert.Equal("""{"a":1}""", text.Text);
		Assert.Null(text.Json);
		Assert.Equal("not json", broken.Text);
	}

	// Cookies and credentials would be kept in the history of the workflow, so they never reach the result.
	[Fact]
	public async Task HeadersThatCarryCredentials_AreLeftOut()
	{
		using HttpStepsHost host = new()
		{
			Respond = static () =>
			{
				HttpResponseMessage response = Answer("x", "text/plain");
				response.Headers.TryAddWithoutValidation("Set-Cookie", "s=1");
				response.Headers.TryAddWithoutValidation("Set-Cookie2", "s=2");
				response.Headers.TryAddWithoutValidation("Authorization", "Bearer t");
				response.Headers.TryAddWithoutValidation("Proxy-Authorization", "Basic t");
				response.Headers.TryAddWithoutValidation("Authentication-Info", "nextnonce=1");
				response.Headers.TryAddWithoutValidation("Proxy-Authentication-Info", "nextnonce=2");
				response.Headers.TryAddWithoutValidation("X-Many", ["a", "b"]);
				return response;
			},
		};

		HttpResultV1 result = await host.SendAsync(new HttpSendRequestV1("crm", "GET", "x"), Cancel).ConfigureAwait(true);

		Assert.Equal("a, b", result.Headers["X-Many"]);
		Assert.True(result.Headers.ContainsKey("Content-Type"));
		Assert.DoesNotContain(result.Headers.Keys, static name => name.Contains("Cookie", StringComparison.OrdinalIgnoreCase)
			|| name.Contains("Authorization", StringComparison.OrdinalIgnoreCase)
			|| name.Contains("Authentication", StringComparison.OrdinalIgnoreCase));
	}

	[Theory]
	[InlineData(HttpStatusCode.InternalServerError, ConnectionFailureReason.Rejected)]
	[InlineData(HttpStatusCode.NotFound, ConnectionFailureReason.Rejected)]
	[InlineData(HttpStatusCode.Unauthorized, ConnectionFailureReason.Unauthorized)]
	[InlineData(HttpStatusCode.Forbidden, ConnectionFailureReason.Unauthorized)]
	public async Task AnErrorStatus_FailsTheStepWithTheStatusOnly(HttpStatusCode status, ConnectionFailureReason reason)
	{
		using HttpStepsHost host = new() { Respond = () => Answer("details-of-the-service", "text/plain", status) };

		ConnectionException failure = await HttpStepsHost.FailsWithAsync<ConnectionException>(
			() => host.SendAsync(new HttpSendRequestV1("crm", "GET", "x"), Cancel)).ConfigureAwait(true);
		HttpResultV1 kept = await host.SendAsync(new HttpSendRequestV1("crm", "GET", "x") { FailOnError = false }, Cancel).ConfigureAwait(true);

		Assert.Equal(reason, failure.Reason);
		Assert.Equal((int)status, failure.StatusCode);
		Assert.DoesNotContain("details-of-the-service", failure.ToString(), StringComparison.Ordinal);
		Assert.Equal((int)status, kept.StatusCode);
		Assert.Equal("details-of-the-service", kept.Text);
	}

	// The connection bounds what is downloaded; this bounds what the history keeps.
	[Theory]
	[InlineData(10, false)]
	[InlineData(11, true)]
	public async Task ABodyAboveTheInlineLimit_FailsTheStep(int length, bool fails)
	{
		using HttpStepsHost host = new(static options => options.MaxInlineBytes = 10) { Respond = () => Answer(new string('a', length), "text/plain") };

		if (!fails)
		{
			HttpResultV1 result = await host.SendAsync(new HttpSendRequestV1("crm", "GET", "x"), Cancel).ConfigureAwait(true);
			Assert.Equal(length, result.Text!.Length);
			return;
		}

		ConnectionException failure = await HttpStepsHost.FailsWithAsync<ConnectionException>(
			() => host.SendAsync(new HttpSendRequestV1("crm", "GET", "x"), Cancel)).ConfigureAwait(true);
		Assert.Equal(ConnectionFailureReason.ResponseTooLarge, failure.Reason);
		Assert.Equal(200, failure.StatusCode);
	}

	[Fact]
	public async Task AHostWithoutTheConnectionServices_DoesNotStart()
	{
		ServiceCollection services = new();
		new RecordingStepWorkerBuilder(services).AddHttpSteps("api");
		await using ServiceProvider provider = services.BuildServiceProvider();

		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(
			() => provider.GetRequiredService<IStartupValidator>().Validate());

		Assert.Contains("AddConnections", failure.Message, StringComparison.Ordinal);
	}

	// JsonHttp* is left unmarked on purpose: its free headers can carry a credential that no mark covers.
	[Fact]
	public async Task TheStepsOfTheLibrary_AreMarked()
	{
		IReadOnlyList<string> violations = await StepMarkRules.FindAsync(
			static builder => builder.AddJsonHttpSteps("json").AddHttpSteps("api"),
			new StepMarkExpectations
			{
				Unmarked = ["json/JsonHttpGet@V1", "json/JsonHttpPost@V1", "json/JsonHttpPut@V1", "json/JsonHttpPatch@V1", "json/JsonHttpDelete@V1"],
				Connections = ["api/Http/Send@V1:request.connection", "api/Http/Download@V1:request.connection", "api/Http/Upload@V1:request.connection",
					"api/Http/GraphQL@V1:request.connection", "api/Http/Soap@V1:request.connection"],
				NotSecret = [],
			},
			Cancel).ConfigureAwait(true);

		Assert.Empty(violations);
	}

	private static HttpResponseMessage Answer(string body, string contentType, HttpStatusCode status = HttpStatusCode.OK)
	{
		ByteArrayContent content = new(Encoding.UTF8.GetBytes(body));
		content.Headers.ContentType = MediaTypeHeaderValue.Parse(contentType);
		return new HttpResponseMessage(status) { Content = content };
	}
}
