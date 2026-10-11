// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui;

/// <summary>
/// Covers what the contracts refuse to hold and what they keep out of logs.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class ContractValidationTests
{
	[Theory]
	[InlineData("..")]
	[InlineData("a/b")]
	[InlineData("a\\b")]
	[InlineData("a b")]
	[InlineData("a%2Fb")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AnApiName_ThatIsNotOnePathSegment_IsRefused(string name)
		=> Assert.Throws<ArgumentException>(() => new UiDownstreamApi(name));

	[Theory]
	[InlineData("api/items")]
	[InlineData("ftp://orders.example/")]
	[InlineData("https://orders.example/?key=1")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AnApiBaseAddress_ThatIsNotAPlainHttpAddress_IsRefused(string address)
		=> Assert.Throws<ArgumentException>(() => new UiDownstreamApi("orders") { ServerBaseAddress = new Uri(address, UriKind.RelativeOrAbsolute) });

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ACredential_LeavesItsValueOutOfItsText()
	{
		ApiCredential credential = new("Authorization", "Bearer secret-token");

		string text = ApiCredentialResult.FromCredential(credential).ToString();

		Assert.Contains("Authorization", text, StringComparison.Ordinal);
		Assert.DoesNotContain("secret-token", text, StringComparison.Ordinal);
	}
}
