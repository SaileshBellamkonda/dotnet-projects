// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Primitives;

namespace GoldBull.Web.WorkflowDemo;

/// <summary>The check on the <c>Origin</c> of a request, on a bare <see cref="HttpContext"/>: no server, no container.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DemoOriginTests
{
	[Fact]
	public async Task Invoke_WithoutAnOrigin_Passes()
	{
		(bool passed, int status) = await RunAsync("localhost:5281", origins: null);

		Assert.True(passed);
		Assert.Equal(StatusCodes.Status200OK, status);
	}

	[Theory]
	[InlineData("localhost:5281", "http://localhost:5281")]
	[InlineData("localhost:5281", "HTTP://LocalHost:5281")]
	[InlineData("127.0.0.1:5281", "http://127.0.0.1:5281")]
	[InlineData("[::1]:5281", "http://[::1]:5281")]
	[InlineData("localhost", "http://localhost")]
	public async Task Invoke_WithTheOriginOfTheRequest_Passes(string host, string origin)
	{
		(bool passed, int status) = await RunAsync(host, origin);

		Assert.True(passed);
		Assert.Equal(StatusCodes.Status200OK, status);
	}

	[Theory]
	[InlineData("localhost:5281", "http://evil.example")]
	[InlineData("localhost:5281", "http://evil.example:5281")]
	[InlineData("localhost:5281", "null")]
	[InlineData("localhost:5281", "")]
	[InlineData("localhost:5281", "http://localhost:5282")]
	[InlineData("localhost:5281", "http://localhost")]
	[InlineData("localhost:5281", "https://localhost:5281")]
	[InlineData("localhost:5281", "http://127.0.0.1:5281")]
	[InlineData("127.0.0.1:5281", "http://localhost:5281")]
	public async Task Invoke_WithAnotherOrigin_AnswersForbiddenAndRunsNothing(string host, string origin)
	{
		(bool passed, int status) = await RunAsync(host, origin);

		Assert.False(passed);
		Assert.Equal(StatusCodes.Status403Forbidden, status);
	}

	[Fact]
	public async Task Invoke_WithTwoOrigins_AnswersForbiddenEvenWhenOneIsTheRequests()
	{
		(bool passed, int status) = await RunAsync("localhost:5281", new StringValues(["http://localhost:5281", "http://evil.example"]));

		Assert.False(passed);
		Assert.Equal(StatusCodes.Status403Forbidden, status);
	}

	private static async Task<(bool Passed, int Status)> RunAsync(string host, StringValues? origins)
	{
		DefaultHttpContext context = new();
		context.Request.Scheme = Uri.UriSchemeHttp;
		context.Request.Host = new HostString(host);
		if (origins is { } value)
		{
			context.Request.Headers["Origin"] = value;
		}

		bool passed = false;
		await DemoOriginCheck.InvokeAsync(
			context,
			_ =>
			{
				passed = true;
				return Task.CompletedTask;
			}).ConfigureAwait(false);

		return (passed, context.Response.StatusCode);
	}
}
