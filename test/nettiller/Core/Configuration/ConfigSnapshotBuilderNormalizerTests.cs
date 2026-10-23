// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// Tests of the normalizer that <see cref="ConfigSnapshotBuilder.Create"/> takes: the hash is made through it, plain and keyed, and the default normalizer stands in when none is given.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConfigSnapshotBuilderNormalizerTests
{
	private const string RAW = "hostname r1\n! rotating-stamp 1001\nend";

	private static readonly byte[] _key = Encoding.ASCII.GetBytes("snapshot-test-key-0123456789abcd");

	private static ConfigNormalizer StampNormalizer()
	{
		ConfigNormalizerOptions options = new();
		options.AdditionalPatterns.Add(@"^! rotating-stamp \d+$");
		return new ConfigNormalizer(options);
	}

	/// <summary>
	/// Verifies that a normalizer that is given is the one that makes the hash: the volatile line it knows is not part of it, and the text of the snapshot still holds the line.
	/// </summary>
	[Fact]
	public void Create_WithANormalizer_HashesThroughIt()
	{
		// Arrange
		ConfigNormalizer normalizer = StampNormalizer();

		// Act
		ConfigSnapshot snapshot = ConfigSnapshotBuilder.Create(RAW, ConfigSource.Running, "generic", redact: false, secretLinePatterns: null, retrieval: null, normalizer: normalizer);

		// Assert
		Assert.Equal(ConfigHash.ComputeNormalized(RAW, "generic", normalizer), snapshot.Sha256);
		Assert.NotEqual(ConfigHash.ComputeNormalized(RAW, "generic", HostNormalizer.Instance), snapshot.Sha256);
		Assert.Contains("rotating-stamp 1001", snapshot.Text, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the keyed hash goes through the normalizer too.
	/// </summary>
	[Fact]
	public void Create_WithANormalizerAndAKeyedHash_HashesThroughIt()
	{
		// Arrange
		ConfigNormalizer normalizer = StampNormalizer();
		ConfigRetrievalOptions retrieval = new() { KeyedHash = true, HashKey = _key };

		// Act
		ConfigSnapshot snapshot = ConfigSnapshotBuilder.Create(RAW, ConfigSource.Running, "generic", redact: true, secretLinePatterns: null, retrieval, normalizer: normalizer);

		// Assert
		Assert.True(snapshot.IsKeyedHash);
		Assert.Equal(ConfigHash.ComputeKeyedNormalized(RAW, _key, "generic", normalizer), snapshot.Sha256);
		Assert.NotEqual(ConfigHash.ComputeKeyedNormalized(RAW, _key, "generic", HostNormalizer.Instance), snapshot.Sha256);
	}
}
