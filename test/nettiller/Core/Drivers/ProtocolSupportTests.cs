// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Drivers;

/// <summary>
/// Tests of the match of a platform with the session protocol of a credential domain (<see cref="ProtocolSupport"/>): the login style of the protocol must be one of the login styles the platform accepts, whatever the
/// protocol is called, and a registration keeps the description it creates once.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ProtocolSupportTests
{
	private static readonly Dictionary<string, TransportLoginStyle[]> _lists = new(StringComparer.Ordinal)
	{
		["authenticated"] = [TransportLoginStyle.TransportAuthenticated],
		["dialog"] = [TransportLoginStyle.InBandDialog],
		["authenticated-then-dialog"] = [TransportLoginStyle.TransportAuthenticated, TransportLoginStyle.InBandDialog],
		["dialog-then-authenticated"] = [TransportLoginStyle.InBandDialog, TransportLoginStyle.TransportAuthenticated],
	};

	/// <summary>
	/// Verifies the match of a list of login styles with a protocol: the login style of the protocol is looked for in the whole list, wherever it stands, and the name of the protocol, which is its identity, plays no part.
	/// </summary>
	/// <param name="name">The name of the protocol.</param>
	/// <param name="login">The login style of the protocol.</param>
	/// <param name="list">The name of the list of the platform in the table of the class.</param>
	/// <param name="accepted">Whether the platform accepts the protocol.</param>
	[Theory]
	[InlineData("ssh", TransportLoginStyle.TransportAuthenticated, "authenticated", true)]
	[InlineData("telnet", TransportLoginStyle.InBandDialog, "dialog", true)]
	[InlineData("replay", TransportLoginStyle.TransportAuthenticated, "authenticated", true)]
	[InlineData("replay", TransportLoginStyle.InBandDialog, "dialog", true)]
	[InlineData("replay", TransportLoginStyle.InBandDialog, "authenticated", false)]
	[InlineData("replay", TransportLoginStyle.TransportAuthenticated, "dialog", false)]
	[InlineData("ssh", TransportLoginStyle.InBandDialog, "authenticated", false)]
	[InlineData("telnet", TransportLoginStyle.TransportAuthenticated, "dialog", false)]
	[InlineData("acme-link", TransportLoginStyle.TransportAuthenticated, "authenticated-then-dialog", true)]
	[InlineData("acme-link", TransportLoginStyle.InBandDialog, "authenticated-then-dialog", true)]
	[InlineData("acme-link", TransportLoginStyle.TransportAuthenticated, "dialog-then-authenticated", true)]
	[InlineData("acme-link", TransportLoginStyle.InBandDialog, "dialog-then-authenticated", true)]
	public void Require_AcceptsOrRefusesAProtocolOfAnyNameByItsLoginStyle(string name, TransportLoginStyle login, string list, bool accepted)
	{
		// Arrange
		PlatformDescriptor platform = new() { Name = "acme_os", AcceptedLogins = _lists[list] };
		TransportDescriptor descriptor = TransportDescriptor.ForCustom(name) with { Login = login };

		// Act
		Exception? failure = Record.Exception(() => ProtocolSupport.Require(platform, descriptor));

		// Assert
		if (accepted)
		{
			Assert.Null(failure);
		}
		else
		{
			Assert.Equal("The driver of this device type does not support the session protocol of this credential domain. Select a protocol that the driver supports with the matching Use...Protocol verb, or use another device type.", Assert.IsType<DeviceUnsupportedException>(failure).Message);
		}
	}

	/// <summary>
	/// Verifies that the descriptor that the match accepts is the one it was given, not a copy.
	/// </summary>
	[Fact]
	public void Require_WithAProtocolThatThePlatformAccepts_ReturnsTheDescriptorItWasGiven()
	{
		// Arrange
		PlatformDescriptor platform = new() { Name = "acme_os" };
		TransportDescriptor descriptor = TransportDescriptor.ForSshLike();

		// Act
		TransportDescriptor accepted = ProtocolSupport.Require(platform, descriptor);

		// Assert
		Assert.Same(descriptor, accepted);
	}

	/// <summary>
	/// Verifies that no descriptor is refused with the fixed text.
	/// </summary>
	[Fact]
	public void Require_WithoutADescriptor_IsRefused()
	{
		// Arrange
		PlatformDescriptor platform = new() { Name = "acme_os" };

		// Act
		DeviceUnsupportedException failure = Assert.Throws<DeviceUnsupportedException>(() => ProtocolSupport.Require(platform, null));

		// Assert
		Assert.Equal("No session protocol is selected for this credential domain. Select one with the matching Use...Protocol verb on the NetTiller builder.", failure.Message);
	}

	/// <summary>
	/// Verifies that the match is refused for a missing platform with the argument exception, not with a refusal that names the protocol.
	/// </summary>
	[Fact]
	public void Require_WithoutAPlatform_Throws()
	{
		// Act
		ArgumentNullException failure = Assert.Throws<ArgumentNullException>(() => ProtocolSupport.Require(null!, TransportDescriptor.ForSshLike()));

		// Assert
		Assert.Equal("platform", failure.ParamName);
	}

	/// <summary>
	/// Verifies that a registration creates the driver for its description once, keeps the description, and shares it with the copies of the registration made for the aliases of a device type.
	/// </summary>
	[Fact]
	public void Registration_CreatesTheDescriptionOnce_AndKeepsIt()
	{
		// Arrange
		PlatformDescriptor description = LinuxShell.Descriptor with { Name = "acme_os" };
		int created = 0;
		DriverRegistration registration = new(() =>
		{
			created++;
			return new DescriptorDriver(description);
		});

		// Act
		PlatformDescriptor first = registration.Platform;
		PlatformDescriptor second = registration.Platform;
		PlatformDescriptor ofACopy = (registration with { }).Platform;

		// Assert
		Assert.Equal("acme_os", first.Name);
		Assert.Same(first, second);
		Assert.Same(first, ofACopy);
		Assert.Equal(1, created);
	}
}
