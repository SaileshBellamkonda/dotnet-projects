// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui;

/// <summary>
/// Covers what the server half of a host and its browser half agree on: the render mode setting and the forwarder's
/// addresses.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class UiHostContractTests
{
	[Theory]
	[InlineData(null, UiRenderMode.Server)]
	[InlineData("", UiRenderMode.Server)]
	[InlineData("Server", UiRenderMode.Server)]
	[InlineData("webassembly", UiRenderMode.WebAssembly)]
	[InlineData(" WebAssembly ", UiRenderMode.WebAssembly)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ARenderMode_IsReadByName(string? value, UiRenderMode expected)
		=> Assert.Equal(expected, UiRenderModeSetting.Parse(value));

	[Theory]
	[InlineData("1")]
	[InlineData("Auto")]
	[InlineData("InteractiveServer")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AnUnknownRenderMode_IsRefused(string value)
		=> Assert.Throws<InvalidOperationException>(() => UiRenderModeSetting.Parse(value));

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void TheForwarderPath_IsRelativeAndEndsWithASlash()
		=> Assert.Equal("_api/orders/", UiHostEndpoints.GetForwarderPath("orders"));

	[Theory]
	[InlineData("")]
	[InlineData("  ")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void TheForwarderPathOfNoApi_IsRefused(string apiName)
		=> Assert.Throws<ArgumentException>(() => UiHostEndpoints.GetForwarderPath(apiName));
}
