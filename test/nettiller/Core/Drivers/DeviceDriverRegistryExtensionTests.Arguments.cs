// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

public sealed partial class DeviceDriverRegistryExtensionTests
{
	#region Arguments

	/// <summary>
	/// Verifies that a platform that is missing is refused: null with a null reference exception, blank with an argument exception.
	/// </summary>
	[Fact]
	public void AddExtension_WithoutAPlatform_Throws()
	{
		// Arrange
		DeviceDriverRegistryBuilder builder = Builder();
		StubExtension extension = new(FIRST_KEY);

		// Act & Assert
		Assert.Equal("platform", Assert.Throws<ArgumentNullException>(() => builder.AddExtension(null!, extension)).ParamName);
		Assert.Equal("platform", Assert.Throws<ArgumentException>(() => builder.AddExtension(" ", extension)).ParamName);
	}

	/// <summary>
	/// Verifies that a missing extension is refused.
	/// </summary>
	[Fact]
	public void AddExtension_WithoutAnExtension_Throws()
	{
		// Arrange
		DeviceDriverRegistryBuilder builder = Builder();

		// Act & Assert
		Assert.Equal("extension", Assert.Throws<ArgumentNullException>(() => builder.AddExtension("acme_os", null!)).ParamName);
	}

	/// <summary>
	/// Verifies that a platform that does not follow the grammar of a platform name is refused, and that the message does not quote it.
	/// </summary>
	[Theory]
	[InlineData("Quoted Marker 3f9a")]
	[InlineData("9acme")]
	[InlineData("acme-os")]
	[InlineData("acme/os")]
	[InlineData("_acme")]
	public void AddExtension_ToAPlatformThatIsNotAName_Throws(string platform)
	{
		// Arrange
		DeviceDriverRegistryBuilder builder = Builder();
		StubExtension extension = new(FIRST_KEY);

		// Act
		ArgumentException added = Assert.Throws<ArgumentException>(() => builder.AddExtension(platform, extension));

		// Assert
		Assert.Equal("platform", added.ParamName);
		Assert.DoesNotContain("Marker", added.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that an extension whose key does not follow the grammar, or that has no key, is refused, and that the message does not quote the key.
	/// </summary>
	[Theory]
	[InlineData("Quoted-Marker-3f9a")]
	[InlineData("")]
	[InlineData(null)]
	public void AddExtension_WithAKeyThatIsNotValid_Throws(string? key)
	{
		// Arrange
		DeviceDriverRegistryBuilder builder = Builder();
		StubExtension extension = new(key!);

		// Act
		ArgumentException added = Assert.Throws<ArgumentException>(() => builder.AddExtension("acme_os", extension));

		// Assert
		Assert.Equal("extension", added.ParamName);
		Assert.DoesNotContain("Marker", added.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that an extension that does not validate is refused at the call, with every path in the message.
	/// </summary>
	[Fact]
	public void AddExtension_WithAnExtensionThatIsNotValid_ThrowsListingEveryPath()
	{
		// Arrange
		DeviceDriverRegistryBuilder builder = Builder();
		StubExtension extension = new(FIRST_KEY) { Problems = ["Member[0]", "Other"] };

		// Act
		ArgumentException added = Assert.Throws<ArgumentException>(() => builder.AddExtension("acme_os", extension));

		// Assert
		Assert.Equal("extension", added.ParamName);
		Assert.Contains("Extensions[acme.first].Member[0]: The stub is broken.", added.Message, StringComparison.Ordinal);
		Assert.Contains("Extensions[acme.first].Other: The stub is broken.", added.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a refused call leaves the builder as it was.
	/// </summary>
	[Fact]
	public void AddExtension_WhenItThrows_LeavesTheBuilderUnchanged()
	{
		// Arrange
		DeviceDriverRegistryBuilder builder = Builder();

		// Act
		_ = Assert.Throws<ArgumentException>(() => builder.AddExtension("acme_os", new StubExtension(FIRST_KEY) { Problems = ["Member"] }));

		// Assert
		Assert.Empty(Read(builder.Build(), "acme_os").Extensions);
	}

	#endregion
}
