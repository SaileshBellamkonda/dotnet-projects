// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.NetTiller.Profiles.Port.PortProfileSamples;

namespace GoldBull.NetTiller.Profiles.Port;

public sealed partial class PortStateProfileTests
{
	/// <summary>
	/// Verifies that a descriptor without a port-state profile has none and is valid, and that a descriptor with a valid one is valid.
	/// </summary>
	[Fact]
	public void Descriptor_WithAndWithoutAPortStateProfile_IsValid()
	{
		// Arrange
		PlatformDescriptor without = Platform("acme_os");
		PlatformDescriptor with = without.WithExtension(Valid());

		// Act & Assert
		Assert.False(without.TryGetExtension(PortStateProfile.KEY, out PortStateProfile? none));
		Assert.Null(none);
		Assert.Empty(without.Validate());
		Assert.True(with.TryGetExtension(PortStateProfile.KEY, out PortStateProfile? held));
		Assert.NotNull(held);
		Assert.Empty(with.Validate());
	}

	/// <summary>
	/// Verifies that the problems of the profile are reported by the descriptor under the path of the extension.
	/// </summary>
	[Fact]
	public void Descriptor_WithAnInvalidPortStateProfile_ReportsTheProblemsUnderTheExtensionPath()
	{
		// Arrange
		PlatformDescriptor descriptor = Platform("acme_os").WithExtension(Valid() with { StatusCommand = "show interfaces", AdminDownPatterns = ["("] });

		// Act
		IReadOnlyList<PlatformViolation> violations = descriptor.Validate();

		// Assert
		Assert.Contains(violations, violation => violation.Path == "Extensions[port-state].StatusCommand");
		Assert.Contains(violations, violation => violation.Path == "Extensions[port-state].AdminDownPatterns[0]");
	}

	/// <summary>
	/// Verifies that a driver of a platform that carries an invalid profile is refused when it is built, with the path of the problem in the message and no value in it.
	/// </summary>
	[Fact]
	public void Driver_OfAPlatformWithAnInvalidPortStateProfile_ThrowsWithThePathAndNoValue()
	{
		// Arrange
		PlatformDescriptor descriptor = Platform("acme_os").WithExtension(Valid() with { StatusCommand = MARKER });

		// Act
		ArgumentException failure = Assert.Throws<ArgumentException>(() => new PlatformDriver(descriptor));

		// Assert
		Assert.Contains("Extensions[port-state].StatusCommand", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(MARKER, failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the excluded device types of a profile do not have to be aliases of the platform that carries it, so that a copy of a descriptor under another name and without the aliases
	/// (<c>descriptor with { Name = ..., Aliases = [] }</c>) is still valid; the entry then excludes nothing.
	/// </summary>
	/// <param name="excluded">The excluded device type.</param>
	[Theory]
	[InlineData("acme_legacy")]
	[InlineData("other_os")]
	[InlineData("acme_os")]
	public void Descriptor_WithAnExcludedDeviceTypeThatIsNotAnAlias_IsValid(string excluded)
	{
		// Arrange
		PlatformDescriptor descriptor = Platform("acme_os").WithExtension(Valid() with { ExceptDeviceTypes = [excluded] });

		// Act
		IReadOnlyList<PlatformViolation> violations = descriptor.Validate();

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Verifies that a blank entry of the excluded device types is reported by the descriptor under the path of the extension.
	/// </summary>
	[Fact]
	public void Descriptor_WithABlankExcludedDeviceType_ReportsItUnderTheExtensionPath()
	{
		// Arrange
		PlatformDescriptor descriptor = Platform("acme_os").WithExtension(Valid() with { ExceptDeviceTypes = [" "] });

		// Act
		IReadOnlyList<PlatformViolation> violations = descriptor.Validate();

		// Assert
		Assert.Contains(violations, violation => violation.Path == "Extensions[port-state].ExceptDeviceTypes[0]");
	}
}
