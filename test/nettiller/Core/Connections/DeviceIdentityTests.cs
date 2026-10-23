// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// Tests of <see cref="DeviceIdentity"/>: the key under which the sessions of a device are counted.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceIdentityTests
{
	/// <summary>
	/// Verifies that a device without a key is identified by its endpoint, with an IPv6 address in brackets.
	/// </summary>
	/// <param name="host">The host.</param>
	/// <param name="port">The port.</param>
	/// <param name="expected">The identity.</param>
	[Theory]
	[InlineData("router1.example.com", 22, "router1.example.com:22")]
	[InlineData("10.0.0.1", 2222, "10.0.0.1:2222")]
	[InlineData("2001:db8::1", 22, "[2001:db8::1]:22")]
	[InlineData("SW01.Example.COM", 2222, "SW01.Example.COM:2222")]
	[InlineData("2001:DB8::A", 830, "[2001:DB8::A]:830")]
	[InlineData("::1", 22, "[::1]:22")]
	[InlineData("fe80::1%eth0", 22, "[fe80::1%eth0]:22")]
	[InlineData("[2001:db8::1]", 22, "[2001:db8::1]:22")]
	[InlineData("[2001:DB8::1]", 65535, "[2001:DB8::1]:65535")]
	[InlineData("10.0.0.1", 1, "10.0.0.1:1")]
	public void KeyOf_WithoutADeviceKey_IsTheEndpoint(string host, int port, string expected)
	{
		// Act and Assert
		Assert.Equal(expected, DeviceIdentity.KeyOf(host, port, deviceKey: null));
	}

	/// <summary>
	/// Verifies that the endpoint of a device without a key is built from a host that is not blank, with the same exception types that the endpoint
	/// spelling has always thrown, and that a device key makes the host irrelevant.
	/// </summary>
	[Fact]
	public void KeyOf_WithABlankHost_ThrowsOnlyWhenThereIsNoDeviceKey()
	{
		// Act and Assert
		Assert.Throws<ArgumentNullException>(() => DeviceIdentity.KeyOf(null!, 22, deviceKey: null));
		Assert.Throws<ArgumentException>(() => DeviceIdentity.KeyOf(string.Empty, 22, deviceKey: null));
		Assert.Throws<ArgumentException>(() => DeviceIdentity.KeyOf("  ", 22, deviceKey: null));
		Assert.Equal("cmdb-17", DeviceIdentity.KeyOf(" ", 22, "cmdb-17"));
	}

	/// <summary>
	/// Verifies that the device key wins over the endpoint, so two addresses of one device share an identity.
	/// </summary>
	[Fact]
	public void KeyOf_WithADeviceKey_IsTheDeviceKey()
	{
		// Act and Assert
		Assert.Equal("cmdb-17", DeviceIdentity.KeyOf("10.0.0.1", 22, "cmdb-17"));
		Assert.Equal("cmdb-17", DeviceIdentity.KeyOf("10.0.0.2", 22, "cmdb-17"));
	}

	/// <summary>
	/// Verifies that no key stays no key and that a key is trimmed.
	/// </summary>
	[Fact]
	public void Normalize_PassesNullAndTrimsAKey()
	{
		// Act and Assert
		Assert.Null(DeviceIdentity.Normalize(null));
		Assert.Equal("cmdb-17", DeviceIdentity.Normalize("  cmdb-17\t"));
		Assert.Equal(new string('k', DeviceIdentity.MAX_KEY_LENGTH), DeviceIdentity.Normalize(new string('k', DeviceIdentity.MAX_KEY_LENGTH)));
	}

	/// <summary>
	/// Verifies that a blank key is refused, and that the message does not quote it.
	/// </summary>
	/// <param name="key">The blank key.</param>
	[Theory]
	[InlineData("")]
	[InlineData("   ")]
	[InlineData("\t")]
	public void Normalize_WithABlankKey_Throws(string key)
	{
		// Act
		ArgumentException failure = Assert.Throws<ArgumentException>(() => DeviceIdentity.Normalize(key));

		// Assert
		Assert.Contains("must not be blank", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a key over the limit is refused without being quoted.
	/// </summary>
	[Fact]
	public void Normalize_WithATooLongKey_ThrowsWithoutQuotingIt()
	{
		// Arrange
		string key = new('k', DeviceIdentity.MAX_KEY_LENGTH + 1);

		// Act
		ArgumentException failure = Assert.Throws<ArgumentException>(() => DeviceIdentity.Normalize(key));

		// Assert
		Assert.Contains("at most 512 characters", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(key, failure.Message, StringComparison.Ordinal);
	}
}
