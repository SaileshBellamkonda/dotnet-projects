// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// Pins the removal of the shared normalizer that needed no container: the type has no static member named <c>Default</c>, and the hash of a configuration is made with a normalizer that the caller names, so that a normalizer that does not
/// know the drivers of the container can no longer make a hash by accident.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConfigNormalizerRemovalTests
{
	// The text of the layout row of the pinned hashes: blank lines, trailing white space, a tab and a lone carriage return.
	private const string LAYOUT_TEXT = "\r\n\r\nhostname r1  \r\ninterface Gi0/1\t\r\n description uplink \r\n\r\n\r\nntp server 10.0.0.1\rend  \r\n\r\n\r\n";

	private static readonly byte[] _key = [.. Enumerable.Repeat((byte)0x0B, 16)];

	/// <summary>
	/// Verifies that the type has no static member named <c>Default</c>, public or not, so that a member that brings the shared normalizer back fails here.
	/// </summary>
	[Fact]
	public void ConfigNormalizer_HasNoStaticMemberNamedDefault()
	{
		// Arrange & Act
		MemberInfo[] members = typeof(ConfigNormalizer).GetMember("Default", MemberTypes.All, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.FlattenHierarchy);

		// Assert
		Assert.Empty(members);
	}

	/// <summary>
	/// Verifies that the hash of a text is not made without a normalizer: a missing normalizer is refused by the name of its parameter, and nothing falls back to another one.
	/// </summary>
	[Fact]
	public void ComputeNormalized_WithoutANormalizer_Throws()
	{
		// Arrange & Act
		ArgumentNullException failure = Assert.Throws<ArgumentNullException>(() => ConfigHash.ComputeNormalized(LAYOUT_TEXT, "cisco_ios", null!));

		// Assert
		Assert.Equal("normalizer", failure.ParamName);
	}

	/// <summary>
	/// Verifies the same for the keyed hash, with a key that is long enough, so that the refusal is the one of the missing normalizer.
	/// </summary>
	[Fact]
	public void ComputeKeyedNormalized_WithoutANormalizer_Throws()
	{
		// Arrange & Act
		ArgumentNullException failure = Assert.Throws<ArgumentNullException>(() => ConfigHash.ComputeKeyedNormalized(LAYOUT_TEXT, _key, "cisco_ios", null!));

		// Assert
		Assert.Equal("normalizer", failure.ParamName);
	}

	/// <summary>
	/// Verifies that the hash made with the normalizer of a host is the hash that is pinned for the layout text under the device type: the normalizer a caller names is the one the pinned hashes were made through.
	/// </summary>
	[Fact]
	public void ComputeNormalized_WithTheNormalizerOfAHost_EqualsThePinnedHash()
	{
		// Arrange & Act
		string hash = ConfigHash.ComputeNormalized(LAYOUT_TEXT, "cisco_ios", HostNormalizer.Instance);

		// Assert
		Assert.Equal("5A15F9BAF1D3DD625D6634937B28F3A23452A35D065D9489D27374DB5C3C0FE3", hash);
	}

	/// <summary>
	/// Verifies that the keyed hash made with the normalizer of a host is the HMAC-SHA256, under a fixed key, of the normalized layout text, which was computed outside this library.
	/// </summary>
	[Fact]
	public void ComputeKeyedNormalized_WithTheNormalizerOfAHost_EqualsTheFixedKeyedHash()
	{
		// Arrange & Act
		string hash = ConfigHash.ComputeKeyedNormalized(LAYOUT_TEXT, _key, "cisco_ios", HostNormalizer.Instance);

		// Assert
		Assert.Equal("85051CC749ADC19D97E1C6B5597FF0A7251514D0F600CA07EBE6ED2C64F2E1D5", hash);
	}

	/// <summary>
	/// Verifies that a snapshot is not built without a normalizer: the missing normalizer is refused by the name of its parameter, before the retrieval options are looked at (a keyed hash without a key would be refused otherwise),
	/// and the text is not hashed with another one.
	/// </summary>
	[Fact]
	public void SnapshotBuilder_WithoutANormalizer_ThrowsBeforeTheOptionsAreChecked()
	{
		// Arrange
		ConfigRetrievalOptions keyedWithoutAKey = new() { KeyedHash = true };

		// Act
		ArgumentNullException failure = Assert.Throws<ArgumentNullException>(() => ConfigSnapshotBuilder.Create("hostname r1", ConfigSource.Running, "cisco_ios", redact: true, secretLinePatterns: null, keyedWithoutAKey, normalizer: null!));

		// Assert
		Assert.Equal("normalizer", failure.ParamName);
	}
}
