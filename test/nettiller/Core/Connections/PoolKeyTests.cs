// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// Tests of <see cref="PoolKey"/>: a session can serve a call only when the device, the device type and every credential are the same, and the key shows none of them.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PoolKeyTests
{
	private static readonly byte[] _hashKey = [.. Enumerable.Range(1, 32).Select(static number => (byte)number)];

	private static ResolvedDevice Device(string identity = "device.example.com:22", string deviceType = "cisco_ios") =>
		new("device.example.com", 22, deviceType, TransportDescriptor.ForSshLike(), null, identity);

	private static DeviceConnectionOptions Connection(
		string? username = "netops",
		string? password = "pw-one",
		string? secret = "enable-one",
		string? privateKey = null,
		string? privateKeyPath = null,
		string? passphrase = null,
		string? enterSequence = null) =>
		new()
		{
			EnterSequence = enterSequence,
			Host = "device.example.com",
			Port = 22,
			DeviceType = "cisco_ios",
			Username = username,
			Password = password,
			PrivilegedModeSecret = secret,
			PrivateKey = privateKey,
			PrivateKeyPath = privateKeyPath,
			PrivateKeyPassphrase = passphrase,
		};

	/// <summary>
	/// Verifies that the same device with the same credentials gives equal keys.
	/// </summary>
	[Fact]
	public void Of_WithTheSameDeviceAndCredentials_GivesEqualKeys()
	{
		// Arrange
		PoolKey first = PoolKey.Of(Device(), Connection(), _hashKey);

		// Act
		PoolKey second = PoolKey.Of(Device(), Connection(), _hashKey);

		// Assert
		Assert.Equal(first, second);
	}

	/// <summary>
	/// Verifies that the identity of the device is compared ignoring case, as the lease coordinator does.
	/// </summary>
	[Fact]
	public void Of_WithTheIdentityInAnotherCase_GivesEqualKeys()
	{
		// Arrange
		PoolKey lower = PoolKey.Of(Device("device.example.com:22"), Connection(), _hashKey);

		// Act
		PoolKey upper = PoolKey.Of(Device("DEVICE.EXAMPLE.COM:22"), Connection(), _hashKey);

		// Assert
		Assert.Equal(lower, upper);
	}

	/// <summary>
	/// Verifies that another device or another device type gives another key.
	/// </summary>
	[Fact]
	public void Of_WithAnotherDeviceOrDeviceType_GivesAnotherKey()
	{
		// Arrange
		PoolKey key = PoolKey.Of(Device(), Connection(), _hashKey);

		// Act
		PoolKey otherDevice = PoolKey.Of(Device("other.example.com:22"), Connection(), _hashKey);
		PoolKey otherType = PoolKey.Of(Device(deviceType: "arista_eos"), Connection(), _hashKey);

		// Assert
		Assert.NotEqual(key, otherDevice);
		Assert.NotEqual(key, otherType);
	}

	/// <summary>
	/// Verifies that every credential is part of the key: a session that logged in as one user never serves a call that asks for another.
	/// </summary>
	/// <param name="member">The credential that differs.</param>
	[Theory]
	[InlineData("username")]
	[InlineData("password")]
	[InlineData("secret")]
	[InlineData("privateKey")]
	[InlineData("privateKeyPath")]
	[InlineData("passphrase")]
	public void Of_WithAnotherCredential_GivesAnotherKey(string member)
	{
		// Arrange
		PoolKey key = PoolKey.Of(Device(), Connection(), _hashKey);
		DeviceConnectionOptions other = member switch
		{
			"username" => Connection(username: "someone-else"),
			"password" => Connection(password: "pw-two"),
			"secret" => Connection(secret: "enable-two"),
			"privateKey" => Connection(privateKey: "key-text"),
			"privateKeyPath" => Connection(privateKeyPath: "/keys/id"),
			_ => Connection(passphrase: "phrase"),
		};

		// Act
		PoolKey changed = PoolKey.Of(Device(), other, _hashKey);

		// Assert
		Assert.NotEqual(key, changed);
	}

	/// <summary>
	/// Verifies that the values are framed, so that moving a character from one credential to the next gives another key, and that a missing value differs from an empty one.
	/// </summary>
	[Fact]
	public void Of_WithCharactersMovedBetweenCredentials_GivesAnotherKey()
	{
		// Arrange
		PoolKey split = PoolKey.Of(Device(), Connection(username: "ab", password: "c"), _hashKey);

		// Act
		PoolKey moved = PoolKey.Of(Device(), Connection(username: "a", password: "bc"), _hashKey);
		PoolKey missing = PoolKey.Of(Device(), Connection(secret: null), _hashKey);
		PoolKey empty = PoolKey.Of(Device(), Connection(secret: string.Empty), _hashKey);

		// Assert
		Assert.NotEqual(split, moved);
		Assert.NotEqual(missing, empty);
	}

	/// <summary>
	/// Verifies that the key depends on the key of the hash, so a key from one pool means nothing to another.
	/// </summary>
	[Fact]
	public void Of_WithAnotherHashKey_GivesAnotherKey()
	{
		// Arrange
		PoolKey key = PoolKey.Of(Device(), Connection(), _hashKey);

		// Act
		PoolKey other = PoolKey.Of(Device(), Connection(), [.. _hashKey.Reverse()]);

		// Assert
		Assert.NotEqual(key, other);
	}

	/// <summary>
	/// Verifies that the text form of a key shows neither the credentials nor their hash.
	/// </summary>
	[Fact]
	public void ToString_ShowsNothing()
	{
		// Arrange
		PoolKey key = PoolKey.Of(Device(), Connection(), _hashKey);

		// Act
		string text = key.ToString();

		// Assert
		Assert.Equal("PoolKey { redacted }", text);
		Assert.DoesNotContain(key.Credentials, text, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that two connections that set another Enter sequence give another key, so a session that was opened with one is not given to a call that asks for the other, and that none and an explicit sequence differ.
	/// </summary>
	[Fact]
	public void Of_WithAnotherEnterSequence_GivesAnotherKey()
	{
		// Arrange
		PoolKey none = PoolKey.Of(Device(), Connection(), _hashKey);

		// Act
		PoolKey carriageReturn = PoolKey.Of(Device(), Connection(enterSequence: "\r"), _hashKey);
		PoolKey lineFeed = PoolKey.Of(Device(), Connection(enterSequence: "\n"), _hashKey);

		// Assert
		Assert.NotEqual(none, carriageReturn);
		Assert.NotEqual(carriageReturn, lineFeed);
		Assert.Equal(carriageReturn, PoolKey.Of(Device(), Connection(enterSequence: "\r"), _hashKey));
	}

	/// <summary>
	/// Verifies that the Enter sequence is not part of the fingerprint of the credentials, which the audit trail uses to tell credentials apart.
	/// </summary>
	[Fact]
	public void Of_WithAnotherEnterSequence_KeepsTheCredentialHash()
	{
		// Act
		PoolKey none = PoolKey.Of(Device(), Connection(), _hashKey);
		PoolKey carriageReturn = PoolKey.Of(Device(), Connection(enterSequence: "\r"), _hashKey);

		// Assert
		Assert.Equal(none.Credentials, carriageReturn.Credentials);
		Assert.Equal(string.Empty, none.EnterSequence);
		Assert.Equal("\r", carriageReturn.EnterSequence);
	}
}
