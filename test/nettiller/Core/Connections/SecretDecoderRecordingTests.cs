// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// Tests of what <c>AddSecretDecoder</c> writes to the feature log: the decoders feed the catalog, one record for each implementation and builder, while the check that two decoders answer to one scheme stays with
/// <see cref="SecretDecoderValidator"/>, which can read the scheme only once the container has created the decoder.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SecretDecoderRecordingTests
{
	private static FeatureRecord[] History(IServiceCollection services) => [.. FeatureLog.For(services).History.Where(static record => record.Seam == FeatureSeams.SECRET_DECODER)];

	/// <summary>
	/// Verifies that a decoder added through the default builder is recorded for the whole container, because it serves every credential domain, under the owner of NetTiller.Core and the name of its type.
	/// </summary>
	[Fact]
	public void AddSecretDecoder_OfATypeThroughTheDefaultBuilder_RecordsItForTheContainer()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithoutDefaultRecords().AddSecretDecoder<VaultDecoder>();

		// Assert
		FeatureRecord record = Assert.Single(History(services));
		Assert.Equal(new FeatureRecord(FeatureSeams.SECRET_DECODER, "VaultDecoder", FeatureAction.Added, FeatureScope.Container, null, FeatureOwners.CORE), record);
		Assert.Empty(FeatureLog.For(services).Findings);
	}

	/// <summary>
	/// Verifies that a decoder added through a keyed builder is recorded for that credential domain only.
	/// </summary>
	[Fact]
	public void AddSecretDecoder_OfATypeThroughAKeyedBuilder_RecordsItForThatDomainOnly()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithoutDefaultRecords(serviceKey: "lab").AddSecretDecoder<VaultDecoder>();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		FeatureRecord record = Assert.Single(History(services));
		Assert.Equal(FeatureScope.Domain, record.Scope);
		Assert.Equal("lab", record.Domain);
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();
		Assert.True(catalog.Has(FeatureSeams.SECRET_DECODER, "VaultDecoder", "lab"));
		Assert.False(catalog.Has(FeatureSeams.SECRET_DECODER, "VaultDecoder"));
	}

	/// <summary>
	/// Verifies that adding the same implementation again to the same builder registers it once and records it once.
	/// </summary>
	[Fact]
	public void AddSecretDecoder_OfTheSameTypeTwice_RecordsItOnce()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithoutDefaultRecords().AddSecretDecoder<VaultDecoder>().AddSecretDecoder<VaultDecoder>();

		// Assert
		_ = Assert.Single(History(services));
		_ = Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(ISecretDecoder));
		Assert.Empty(FeatureLog.For(services).Findings);
	}

	/// <summary>
	/// Verifies that the default builder and a keyed builder that add the same implementation are two items and no problem, because the decoders of a domain are its own and the shared ones.
	/// </summary>
	[Fact]
	public void AddSecretDecoder_FromTheDefaultAndAKeyedBuilder_AreTwoItemsAndNoProblem()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithoutDefaultRecords().AddSecretDecoder<VaultDecoder>();
		_ = services.AddNetTillerWithoutDefaultRecords(serviceKey: "lab").AddSecretDecoder<VaultDecoder>();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal(2, History(services).Length);
		Assert.Empty(FeatureLog.For(services).Findings);
		_ = provider.GetRequiredService<IOptions<NetTillerOptions>>().Value;
	}

	/// <summary>
	/// Verifies that an instance is recorded under the name of its type, not under its scheme: two instances of one type with two schemes are both registered and are one item in the catalog.
	/// </summary>
	[Fact]
	public void AddSecretDecoder_OfTwoInstancesOfOneType_RegistersBothAndRecordsTheTypeOnce()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithoutDefaultRecords().AddSecretDecoder(new SchemeDecoder("one")).AddSecretDecoder(new SchemeDecoder("two"));

		// Assert
		FeatureRecord record = Assert.Single(History(services));
		Assert.Equal("SchemeDecoder", record.Key);
		Assert.Equal(2, services.Count(static descriptor => descriptor.ServiceType == typeof(ISecretDecoder)));
	}

	/// <summary>
	/// Verifies that the key of a generic implementation is a valid name, so that recording a decoder never makes the verb throw.
	/// </summary>
	[Fact]
	public void AddSecretDecoder_OfAGenericType_RecordsAValidName()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithoutDefaultRecords().AddSecretDecoder<GenericDecoder<int>>();

		// Assert
		FeatureRecord record = Assert.Single(History(services));
		Assert.Equal("GenericDecoder_1", record.Key);
		Assert.True(FeatureNames.IsValidName(record.Key));
	}

	/// <summary>
	/// Verifies that the check of the schemes stays with the validator of the decoders: two implementations that answer to one scheme are two items in the catalog and a problem of the decoder validator, not of the features.
	/// </summary>
	[Fact]
	public void AddSecretDecoder_OfTwoTypesWithOneScheme_StaysAProblemOfTheDecoderValidator()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithoutDefaultRecords().AddSecretDecoder<VaultDecoder>().AddSecretDecoder<OtherVaultDecoder>();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<NetTillerOptions>>().Value);

		// Assert
		Assert.Equal([SecretDecoders.ConflictMessage("vault")], failure.Failures);
		Assert.Equal(["VaultDecoder", "OtherVaultDecoder"], provider.GetRequiredService<FeatureCatalog>().Effective.Select(static record => record.Key));
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Instantiated by the dependency injection container under test.")]
	private class VaultDecoder : ISecretDecoder
	{
		public string Scheme => "vault";

		public ValueTask<string?> DecodeAsync(string reference, CancellationToken cancellationToken) => ValueTask.FromResult<string?>("secret");
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Instantiated by the dependency injection container under test.")]
	private sealed class OtherVaultDecoder : VaultDecoder;

	private sealed class SchemeDecoder(string scheme) : ISecretDecoder
	{
		public string Scheme => scheme;

		public ValueTask<string?> DecodeAsync(string reference, CancellationToken cancellationToken) => ValueTask.FromResult<string?>("secret");
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Instantiated by the dependency injection container under test.")]
	private sealed class GenericDecoder<T> : ISecretDecoder
	{
		public string Scheme => "generic";

		public ValueTask<string?> DecodeAsync(string reference, CancellationToken cancellationToken) => ValueTask.FromResult<string?>(typeof(T).Name);
	}
}
