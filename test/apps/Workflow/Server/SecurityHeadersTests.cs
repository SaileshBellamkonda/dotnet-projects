// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.RegularExpressions;

using AngleSharp.Dom;
using AngleSharp.Html.Parser;

namespace GoldBull.Apps.Workflow.Server;

/// <summary>
/// Proves the host sends the security headers on every kind of response, and that the nonce of the policy is the one on the
/// inline scripts of the page.
/// </summary>
[Collection(nameof(WorkflowServerCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class SecurityHeadersTests
{
	[Theory]
	[InlineData("/hubs/default/instances")]
	[InlineData("/not-found")]
	[InlineData("/_content/Lumeo/css/lumeo.css")]
	public async Task EveryKindOfResponse_CarriesTheSecurityHeadersAndANonceInThePolicy(string path)
	{
		using WorkflowServerFactory factory = new();
		using WebApplicationFactory<Program> host = factory.WithClient(new FakeWorkflowApiClient());
		using HttpClient client = host.CreateClient();

		using HttpResponseMessage response = await client.GetAsync(new Uri(path, UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal("nosniff", Single(response, "X-Content-Type-Options"));
		Assert.Equal("DENY", Single(response, "X-Frame-Options"));
		Assert.Equal("strict-origin-when-cross-origin", Single(response, "Referrer-Policy"));
		Assert.Matches(NoncePattern(), Single(response, "Content-Security-Policy"));
	}

	[Theory]
	[InlineData(UiRenderMode.Server)]
	[InlineData(UiRenderMode.WebAssembly)]
	public async Task ThePolicyOfTheShell_IsNotReplacedByTheOneOfTheFramework(UiRenderMode renderMode)
	{
		using WorkflowServerFactory factory = new(renderMode: renderMode);
		using WebApplicationFactory<Program> host = factory.WithClient(new FakeWorkflowApiClient());
		using HttpClient client = host.CreateClient();

		using HttpResponseMessage response = await client.GetAsync(new Uri("/hubs/default/instances", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Blazor and the anti-forgery token answer with frame-ancestors 'self' and SAMEORIGIN of their own, which would win.
		Assert.Equal("DENY", Single(response, "X-Frame-Options"));
		string policy = Single(response, "Content-Security-Policy");
		Assert.Contains("frame-ancestors 'none'", policy, StringComparison.Ordinal);
		Assert.Equal(renderMode == UiRenderMode.WebAssembly, policy.Contains("'wasm-unsafe-eval'", StringComparison.Ordinal));
	}

	[Fact]
	public async Task TheNotFoundPage_IsAnswered404WithTheHeaders()
	{
		using WorkflowServerFactory factory = new();
		using WebApplicationFactory<Program> host = factory.WithClient(new FakeWorkflowApiClient());
		using HttpClient client = host.CreateClient();

		using HttpResponseMessage response = await client.GetAsync(new Uri("/no/such/page", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
		Assert.Matches(NoncePattern(), Single(response, "Content-Security-Policy"));
	}

	[Fact]
	public async Task TheNonceOfTheHeader_IsTheOneOnTheInlineScriptsOfThePage()
	{
		using WorkflowServerFactory factory = new();
		using WebApplicationFactory<Program> host = factory.WithClient(new FakeWorkflowApiClient());
		using HttpClient client = host.CreateClient();

		using HttpResponseMessage response = await client.GetAsync(new Uri("/hubs/default/instances", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);
		string body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);
		using IDocument document = await new HtmlParser().ParseDocumentAsync(body, TestContext.Current.CancellationToken).ConfigureAwait(true);

		string nonce = NoncePattern().Match(Single(response, "Content-Security-Policy")).Groups["nonce"].Value;
		IElement[] executed = [.. document.QuerySelectorAll("script:not([src]):not([type='application/json'])")];
		Assert.Equal(2, executed.Length);
		Assert.All(executed, script => Assert.Equal(nonce, script.GetAttribute("nonce")));
	}

	[Fact]
	public async Task TheNonce_IsNewForEveryRequest()
	{
		using WorkflowServerFactory factory = new();
		using WebApplicationFactory<Program> host = factory.WithClient(new FakeWorkflowApiClient());
		using HttpClient client = host.CreateClient();

		using HttpResponseMessage first = await client.GetAsync(new Uri("/hubs/default/instances", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);
		using HttpResponseMessage second = await client.GetAsync(new Uri("/hubs/default/instances", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.NotEqual(Single(first, "Content-Security-Policy"), Single(second, "Content-Security-Policy"));
	}

	private static string Single(HttpResponseMessage response, string name)
		=> Assert.Single(response.Headers.TryGetValues(name, out IEnumerable<string>? values) ? values : response.Content.Headers.GetValues(name));

	[GeneratedRegex("script-src 'self' 'nonce-(?<nonce>[A-Za-z0-9+/=]{24})'", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex NoncePattern();
}
