// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the removal of a secret decoder from a place that also holds registrations whose decoder is not known yet (a factory, or a type that is keyed): the decoder of the scheme goes and the others stay.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SecretDecoderRemovalShapesTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <summary>
	/// Verifies that the decoder of the scheme is removed while a decoder registered by a factory, and one registered by type, keep answering for their own schemes.
	/// </summary>
	/// <param name="key">The credential domain, or <see langword="null"/> for the default builder.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("lab")]
	public async Task RemoveSecretDecoder_BesideAFactoryAndATypeRegistration_RemovesOnlyTheScheme(string? key)
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTiller(serviceKey: key);
		_ = builder.AddSecretDecoder(RecordingSecretDecoder.Fixed("vault", "fake-vault"));
		if (key is null)
		{
			_ = services.AddSingleton<ISecretDecoder>(static _ => RecordingSecretDecoder.Fixed("env", "fake-env"));
			_ = services.AddSingleton<ISecretDecoder, FileDecoder>();
		}
		else
		{
			_ = services.AddKeyedSingleton<ISecretDecoder>(key, static (_, _) => RecordingSecretDecoder.Fixed("env", "fake-env"));
			_ = services.AddKeyedSingleton<ISecretDecoder, FileDecoder>(key);
		}

		// Act
		_ = builder.RemoveSecretDecoder("vault");
		using ServiceProvider provider = services.BuildServiceProvider();
		SecretDecoders decoders = SecretDecoders.Of(provider, key);

		// Assert
		Assert.Equal("fake-env", await decoders.ResolveAsync("secret:env:x", SecretMember.Password, Ct));
		Assert.Equal("fake-file", await decoders.ResolveAsync("secret:file:x", SecretMember.Password, Ct));
		_ = await Assert.ThrowsAsync<DeviceAuthenticationException>(async () => await decoders.ResolveAsync("secret:vault:x", SecretMember.Password, Ct));
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The container creates it from its type.")]
	private sealed class FileDecoder : ISecretDecoder
	{
		public string Scheme => "file";

		public ValueTask<string?> DecodeAsync(string reference, CancellationToken cancellationToken) => ValueTask.FromResult<string?>("fake-file");
	}
}
