// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Claims;
using System.Text;

using GoldBull.Ui.Shell.Server.SignIn;

using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ui.Shell.Server;

/// <summary>
/// The pages that the server half writes itself link an icon, so that a browser does not ask the server for
/// <c>/favicon.ico</c>: the icon that a shell names, and an empty one when none does.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class UiSignInPagesTests
{
	private const string PACKAGE_ICON = "_content/GoldBull.Ui.Shell/favicon.svg";

	// Both pages go through the same writer; each is held to every rule.
	public static TheoryData<string> Pages => ["sign-out", "access-denied"];

	[Theory]
	[MemberData(nameof(Pages))]
	public async Task WithoutAShell_ThePageLinksAnEmptyIcon(string page)
	{
		string html = await WriteAsync(page, icon: null).ConfigureAwait(true);

		Assert.Contains("<link rel=\"icon\" href=\"data:,\" />", html, StringComparison.Ordinal);
		Assert.DoesNotContain("favicon", html, StringComparison.Ordinal);
	}

	[Theory]
	[MemberData(nameof(Pages))]
	public async Task TheIconOfTheShell_IsLinkedWithItsType(string page)
	{
		string html = await WriteAsync(page, new FixedIcon(PACKAGE_ICON, "image/svg+xml")).ConfigureAwait(true);

		// The encoder writes the plus of the media type as a character reference, which a browser reads back as the plus.
		Assert.Contains($"<link rel=\"icon\" type=\"image/svg&#x2B;xml\" href=\"{PACKAGE_ICON}\" />", html, StringComparison.Ordinal);
	}

	[Theory]
	[MemberData(nameof(Pages))]
	public async Task AnIconWithoutAType_IsLinkedWithoutOne(string page)
	{
		string html = await WriteAsync(page, new FixedIcon("brand/icon.png", mediaType: null)).ConfigureAwait(true);

		Assert.Contains("<link rel=\"icon\" href=\"brand/icon.png\" />", html, StringComparison.Ordinal);
		Assert.DoesNotContain(" type=", html.Split("<title>")[0], StringComparison.Ordinal);
	}

	// The document of the shell has <base href> at the application base, which an address relative to it is read against; so has the page.
	[Theory]
	[InlineData("", "/", "/authentication/logout")]
	[InlineData("/app", "/app/", "/app/authentication/logout")]
	[InlineData("/a b", "/a%20b/", "/a%20b/authentication/logout")]
	public async Task TheBase_IsTheApplicationBase_SoThatARelativeIconMeansWhatItMeansInTheDocument(string pathBase, string expectedBase, string expectedAction)
	{
		string html = await WriteAsync("sign-out", new FixedIcon(PACKAGE_ICON, "image/svg+xml"), pathBase).ConfigureAwait(true);

		Assert.Contains($"<base href=\"{expectedBase}\" />", html, StringComparison.Ordinal);
		// The links that were absolute paths stay so: they already carry the path base.
		Assert.Contains($"<form method=\"post\" action=\"{expectedAction}\">", html, StringComparison.Ordinal);
	}

	[Fact]
	public async Task AnAddressThatIsMarkup_IsEncoded()
	{
		string html = await WriteAsync("access-denied", new FixedIcon("x\"><script>alert(1)</script>", "image/svg+xml\"")).ConfigureAwait(true);

		Assert.DoesNotContain("<script>", html, StringComparison.Ordinal);
		Assert.DoesNotContain("svg+xml\"", html, StringComparison.Ordinal);
	}

	[Fact]
	public async Task TheAccessDeniedPage_SaysWhoIsSignedIn_AndOffersTheStartPageAndAnotherAccount()
	{
		string html = await WriteAsync("access-denied", icon: null, "/app", new Claim(ClaimTypes.Name, "alice<b>")).ConfigureAwait(true);

		Assert.Contains("<p>You do not have permission to open this page.</p>", html, StringComparison.Ordinal);
		Assert.Contains("You are signed in as alice&lt;b&gt;.", html, StringComparison.Ordinal);
		Assert.Contains("<a href=\"/app/\">Go to the start page</a>", html, StringComparison.Ordinal);
		Assert.Contains("<a href=\"/app/authentication/logout\">Sign in with another account</a>", html, StringComparison.Ordinal);
	}

	private static async Task<string> WriteAsync(string page, IUiDocumentIcon? icon, string pathBase = "", Claim? name = null)
	{
		ServiceCollection services = new();

		if (icon is not null)
		{
			services.AddSingleton(icon);
		}

		ServiceProvider provider = services.BuildServiceProvider();
		await using (provider.ConfigureAwait(true))
		{
			DefaultHttpContext context = new() { RequestServices = provider };
			context.Request.PathBase = pathBase;

			if (name is not null)
			{
				context.User = new ClaimsPrincipal(new ClaimsIdentity([name], "test"));
			}

			using MemoryStream body = new();
			context.Response.Body = body;

			await (page == "sign-out"
				? UiSignInPages.WriteSignOutConfirmationAsync(context, new AntiforgeryTokenSet("request-token", "cookie-token", "__RequestVerificationToken", "RequestVerificationToken"))
				: UiSignInPages.WriteAccessDeniedAsync(context)).ConfigureAwait(true);

			return Encoding.UTF8.GetString(body.ToArray());
		}
	}

	private sealed class FixedIcon(string href, string? mediaType) : IUiDocumentIcon
	{
		public string Href { get; } = href;

		public string? MediaType { get; } = mediaType;
	}
}
