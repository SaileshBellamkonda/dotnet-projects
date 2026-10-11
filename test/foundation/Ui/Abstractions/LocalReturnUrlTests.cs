// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui;

/// <summary>
/// Covers which return addresses <see cref="LocalReturnUrl"/> lets a redirect use.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class LocalReturnUrlTests
{
	[Theory]
	[InlineData("/")]
	[InlineData("/reports")]
	[InlineData("/app/workflow/instances?status=Failed&page=2#history")]
	[InlineData("/workflow/entities/counter/a%2Fb")]
	[InlineData("/search?q=first%0Asecond")]
	[InlineData("/files?path=C%3A%5Ctemp")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	[SuppressMessage("Design", "CA1054:URI-like parameters should not be strings", Justification = "The method under test takes untrusted text.")]
	public void Normalize_OfALocalPath_KeepsIt(string returnUrl)
	{
		string normalized = LocalReturnUrl.Normalize(returnUrl);

		Assert.Equal(returnUrl, normalized);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData(" ")]
	[InlineData("reports")]
	[InlineData("~/reports")]
	// Read by a browser as another host.
	[InlineData("//evil.example")]
	[InlineData("/\\evil.example")]
	[InlineData("\\\\evil.example")]
	// Absolute.
	[InlineData("https://evil.example/")]
	[InlineData("javascript:alert(1)")]
	// Browsers drop these characters while parsing, which leaves two slashes.
	[InlineData("/\t/evil.example")]
	[InlineData("/\r\n/evil.example")]
	[InlineData(" //evil.example")]
	// The same shapes behind one or several layers of percent-encoding.
	[InlineData("%2F%2Fevil.example")]
	[InlineData("/%2Fevil.example")]
	[InlineData("/%2f%2fevil.example")]
	[InlineData("/%5Cevil.example")]
	[InlineData("/%252Fevil.example")]
	[InlineData("/%25252525252Fevil.example")]
	[InlineData("/%09/evil.example")]
	[InlineData("https%3A%2F%2Fevil.example")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	[SuppressMessage("Design", "CA1054:URI-like parameters should not be strings", Justification = "The method under test takes untrusted text.")]
	public void Normalize_OfAnythingElse_UsesTheFallback(string? returnUrl)
	{
		string normalized = LocalReturnUrl.Normalize(returnUrl, "/app/");

		Assert.Equal("/app/", normalized);
		Assert.False(LocalReturnUrl.IsLocal(returnUrl));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Normalize_WithoutAFallback_UsesTheRoot()
	{
		string normalized = LocalReturnUrl.Normalize("//evil.example");

		Assert.Equal("/", normalized);
	}
}
