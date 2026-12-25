// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory;

/// <summary>
/// Tests of <see cref="InventoryServerIdentity"/>: two sources of one server give one identity, and no credential of an address is kept.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class InventoryServerIdentityTests
{
	/// <summary>
	/// Verifies that the address is the host in lower case, the port and the path without a trailing slash.
	/// </summary>
	/// <param name="baseAddress">The base address of a server.</param>
	/// <param name="expected">The address of the identity.</param>
	[Theory]
	[InlineData("https://Inventory.EXAMPLE/NetBox/", "inventory.example:443/NetBox")]
	[InlineData("https://inventory.example", "inventory.example:443")]
	[InlineData("http://inventory.example:8080/", "inventory.example:8080")]
	[InlineData("https://[2001:db8::1]:8443/api", "[2001:db8::1]:8443/api")]
	public void Address_OfABaseAddress_IsHostPortAndPath(string baseAddress, string expected) => Assert.Equal(expected, new InventoryServerIdentity("netbox", new Uri(baseAddress)).Address);

	/// <summary>
	/// Verifies that a user name, a password, a query and a fragment of the address are dropped.
	/// </summary>
	[Fact]
	public void Address_OfABaseAddressWithSecrets_HoldsNone()
	{
		// Act
		InventoryServerIdentity identity = new("netbox", new Uri("https://reader:hunter2@inventory.example:8443/?token=abc123#part"));

		// Assert
		Assert.Equal("inventory.example:8443", identity.Address);
		Assert.DoesNotContain("hunter2", identity.ToString(), StringComparison.Ordinal);
		Assert.DoesNotContain("abc123", identity.ToString(), StringComparison.Ordinal);
		Assert.DoesNotContain("reader", identity.ToString(), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that two spellings of one server are equal.
	/// </summary>
	[Fact]
	public void Equals_OfTwoSpellingsOfOneServer_IsTrue() =>
		Assert.Equal(new InventoryServerIdentity("netbox", new Uri("https://inventory.example/")), new InventoryServerIdentity("netbox", new Uri("https://someone@INVENTORY.example:443")));

	/// <summary>
	/// Verifies that another port, path or kind is another server.
	/// </summary>
	/// <param name="kind">The kind of the other server.</param>
	/// <param name="baseAddress">The base address of the other server.</param>
	[Theory]
	[InlineData("netbox", "https://inventory.example:8443/")]
	[InlineData("netbox", "https://inventory.example/second")]
	[InlineData("nautobot", "https://inventory.example/")]
	public void Equals_OfAnotherServer_IsFalse(string kind, string baseAddress) =>
		Assert.NotEqual(new InventoryServerIdentity("netbox", new Uri("https://inventory.example/")), new InventoryServerIdentity(kind, new Uri(baseAddress)));

	/// <summary>
	/// Verifies that a relative address is refused with a message that does not quote it, and that a kind must say something.
	/// </summary>
	[Fact]
	public void Constructor_WithAnUnusableArgument_Throws()
	{
		// Act
		ArgumentException relative = Assert.Throws<ArgumentException>("baseAddress", () => new InventoryServerIdentity("netbox", new Uri("secret/path", UriKind.Relative)));

		// Assert
		Assert.DoesNotContain("secret", relative.Message, StringComparison.Ordinal);
		_ = Assert.Throws<ArgumentException>("kind", () => new InventoryServerIdentity(" ", new Uri("https://inventory.example/")));
		_ = Assert.Throws<ArgumentNullException>("kind", () => new InventoryServerIdentity(null!, new Uri("https://inventory.example/")));
		_ = Assert.Throws<ArgumentNullException>("baseAddress", () => new InventoryServerIdentity("netbox", null!));
	}
}
