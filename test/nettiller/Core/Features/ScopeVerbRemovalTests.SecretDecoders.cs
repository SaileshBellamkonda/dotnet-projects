// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Connections;

namespace GoldBull.NetTiller.Core.Features;

public sealed partial class ScopeVerbRemovalTests
{
	#region Secret decoders

	/// <summary>
	/// Verifies that a decoder that was added by type loses its scheme when the scheme is removed, although the scheme is known only once the container has created the decoder.
	/// </summary>
	[Fact]
	public async Task RemoveSecretDecoder_OfADecoderAddedByType_StopsItAnsweringTheScheme()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithoutDefaultRecords().AddSecretDecoder<VaultDecoder>().AddSecretDecoder<EnvDecoder>();

		// Act
		_ = services.AddNetTillerWithoutDefaultRecords().RemoveSecretDecoder("vault");
		using ServiceProvider provider = services.BuildServiceProvider();
		SecretDecoders decoders = SecretDecoders.Of(provider, null);

		// Assert
		Assert.Equal("from-env-fake-1", await decoders.ResolveAsync("secret:env:X", SecretMember.Password, TestContext.Current.CancellationToken));
		_ = await Assert.ThrowsAsync<DeviceAuthenticationException>(async () => await decoders.ResolveAsync("secret:vault:X", SecretMember.Password, TestContext.Current.CancellationToken));
	}

	/// <summary>
	/// Verifies that removing a scheme that none of the decoders added by type answers is information, written once the container has created the decoders and the scheme can be told, and that a removal that
	/// matched a decoder writes none.
	/// </summary>
	[Fact]
	public void RemoveSecretDecoder_OfASchemeNoDecoderAddedByTypeAnswers_IsInformationOnceTheDecodersAreComposed()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithoutDefaultRecords().AddSecretDecoder<VaultDecoder>().RemoveSecretDecoder("nowhere").RemoveSecretDecoder("vault");
		using ServiceProvider provider = services.BuildServiceProvider();
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();
		int before = catalog.Findings.Count;

		// Act
		_ = SecretDecoders.Of(provider, null);
		_ = SecretDecoders.Of(provider, null);

		// Assert
		Assert.Equal(0, before);
		FeatureFinding finding = Assert.Single(catalog.Findings);
		Assert.Equal(new FeatureFinding(FeatureSeams.SECRET_DECODER, "nowhere", null, FeatureSeverity.Information, FeatureOperations.NOTHING_TO_REMOVE, FeatureOwners.CORE), finding);
	}

	/// <summary>
	/// Verifies that a removal applies to the decoders that were registered before it: a decoder for the scheme that is added afterwards answers.
	/// </summary>
	[Fact]
	public async Task RemoveSecretDecoder_ThenAddADecoderForTheScheme_TheNewDecoderAnswers()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithoutDefaultRecords().AddSecretDecoder<VaultDecoder>().RemoveSecretDecoder("vault").AddSecretDecoder(RecordingSecretDecoder.Fixed("vault", "from-new-fake-1"));
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		SecretDecoders decoders = SecretDecoders.Of(provider, null);

		// Assert
		Assert.Equal("from-new-fake-1", await decoders.ResolveAsync("secret:vault:X", SecretMember.Password, TestContext.Current.CancellationToken));
		Assert.Empty(decoders.Problems);
	}

	/// <summary>
	/// Verifies that the default builder removes the shared decoders and a keyed builder those of its own domain, so that after a keyed removal the shared decoder serves that domain again.
	/// </summary>
	[Fact]
	public async Task RemoveSecretDecoder_FromAKeyedBuilder_RemovesTheDecoderOfThatDomainOnly()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithoutDefaultRecords().AddSecretDecoder<VaultDecoder>();
		_ = services.AddNetTillerWithoutDefaultRecords(serviceKey: "lab").AddSecretDecoder<OtherVaultDecoder>();

		// Act
		_ = services.AddNetTillerWithoutDefaultRecords(serviceKey: "lab").RemoveSecretDecoder("vault");
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal("from-vault-fake-1", await SecretDecoders.Of(provider, "lab").ResolveAsync("secret:vault:X", SecretMember.Password, TestContext.Current.CancellationToken));
		Assert.Equal("from-vault-fake-1", await SecretDecoders.Of(provider, null).ResolveAsync("secret:vault:X", SecretMember.Password, TestContext.Current.CancellationToken));
	}

	/// <summary>
	/// Verifies that an instance that was added with a known scheme leaves the catalog with its removal, and that the removal is recorded under the scheme.
	/// </summary>
	[Fact]
	public void RemoveSecretDecoder_OfAnInstance_RemovesItsEntryFromTheCatalog()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithoutDefaultRecords().AddSecretDecoder(new VaultDecoder());

		// Act
		_ = services.AddNetTillerWithoutDefaultRecords().RemoveSecretDecoder("vault");
		FeatureCatalog catalog = Catalog(services);

		// Assert
		Assert.DoesNotContain(catalog.Effective, static record => record.Seam == FeatureSeams.SECRET_DECODER);
		Assert.Contains(catalog.History, static record => record.Action == FeatureAction.Removed && record.Key == "vault");
		Assert.DoesNotContain(catalog.Findings, static finding => finding.Severity == FeatureSeverity.Problem);
	}

	/// <summary>
	/// Verifies that a scheme that breaks the grammar, or is missing, is refused with a message that does not repeat it.
	/// </summary>
	[Fact]
	public void RemoveSecretDecoder_WithABadScheme_IsRefused()
	{
		// Arrange
		INetTillerBuilder builder = new ServiceCollection().AddNetTillerWithoutDefaultRecords();

		// Act
		ArgumentException bad = Assert.Throws<ArgumentException>(() => builder.RemoveSecretDecoder("Bad Scheme"));

		// Assert
		Assert.DoesNotContain("Bad Scheme", bad.Message, StringComparison.Ordinal);
		_ = Assert.Throws<ArgumentNullException>(() => builder.RemoveSecretDecoder(null!));
		_ = Assert.Throws<ArgumentNullException>(static () => SecretDecoderBuilderExtensions.RemoveSecretDecoder(null!, "vault"));
	}

	#endregion
}
