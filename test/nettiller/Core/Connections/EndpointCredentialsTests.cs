// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the tests exercise the experimental credential members

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// Tests of <see cref="EndpointCredentials"/>: every secret member of the credentials of an endpoint goes through the decoders, with the length and character rules of its kind.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class EndpointCredentialsTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static DeviceCredentials One(string member, string value) => member switch
	{
		nameof(DeviceCredentials.Password) => new(Password: value),
		nameof(DeviceCredentials.PrivilegedModeSecret) => new(PrivilegedModeSecret: value),
		nameof(DeviceCredentials.PrivateKey) => new(PrivateKey: value),
		nameof(DeviceCredentials.PrivateKeyPassphrase) => new(PrivateKeyPassphrase: value),
		nameof(DeviceCredentials.Token) => new() { Token = value },
		nameof(DeviceCredentials.ClientCertificatePem) => new() { ClientCertificatePem = value },
		nameof(DeviceCredentials.ClientCertificateKeyPem) => new() { ClientCertificateKeyPem = value },
		_ => new() { Additional = new Dictionary<string, string> { ["community"] = value } },
	};

	/// <summary>
	/// Verifies that a reference in any member is decoded, and that the user name is trimmed and never decoded.
	/// </summary>
	/// <param name="member">The member that holds the reference.</param>
	[Theory]
	[InlineData(nameof(DeviceCredentials.Password))]
	[InlineData(nameof(DeviceCredentials.PrivilegedModeSecret))]
	[InlineData(nameof(DeviceCredentials.PrivateKey))]
	[InlineData(nameof(DeviceCredentials.PrivateKeyPassphrase))]
	[InlineData(nameof(DeviceCredentials.Token))]
	[InlineData(nameof(DeviceCredentials.ClientCertificatePem))]
	[InlineData(nameof(DeviceCredentials.ClientCertificateKeyPem))]
	[InlineData(nameof(DeviceCredentials.Additional))]
	public async Task ResolveAsync_WithAReference_DecodesTheMember(string member)
	{
		// Arrange
		SecretDecoders decoders = SecretDecoders.Create([RecordingSecretDecoder.Fixed("vault", "decoded-fake")]);
		DeviceCredentials credentials = One(member, "secret:vault:ref-fake") with { Username = " secret:vault:name " };

		// Act
		DeviceCredentials decoded = await EndpointCredentials.ResolveAsync(credentials, decoders, Ct);

		// Assert
		Assert.Equal(One(member, "decoded-fake") with { Username = "secret:vault:name" }, decoded);
	}

	/// <summary>
	/// Verifies that the two certificate members may hold line breaks and be long, as a private key may, and that a token and a bag value may not.
	/// </summary>
	/// <param name="member">The member that is decoded.</param>
	/// <param name="isPem">Whether the member is PEM text.</param>
	[Theory]
	[InlineData(nameof(DeviceCredentials.ClientCertificatePem), true)]
	[InlineData(nameof(DeviceCredentials.ClientCertificateKeyPem), true)]
	[InlineData(nameof(DeviceCredentials.Token), false)]
	[InlineData(nameof(DeviceCredentials.Additional), false)]
	public async Task ResolveAsync_AppliesTheLimitsOfTheMember(string member, bool isPem)
	{
		// Arrange
		int limit = isPem ? SecretDecoders.MAX_PRIVATE_KEY_LENGTH : SecretDecoders.MAX_LENGTH;
		DeviceCredentials credentials = One(member, "secret:vault:ref-fake");
		ValueTask<DeviceCredentials> Decode(string value) => EndpointCredentials.ResolveAsync(credentials, SecretDecoders.Create([RecordingSecretDecoder.Fixed("vault", value)]), Ct);

		// Act and Assert
		Assert.Equal(One(member, new string('a', limit)), await Decode(new string('a', limit)));
		DeviceAuthenticationException tooLong = await Assert.ThrowsAsync<DeviceAuthenticationException>(async () => await Decode(new string('a', limit + 1)));
		Assert.Contains($"{member} of the device credentials", tooLong.Message, StringComparison.Ordinal);
		if (isPem)
		{
			Assert.Equal(One(member, "line-fake\nline-fake"), await Decode("line-fake\nline-fake"));
		}
		else
		{
			_ = await Assert.ThrowsAsync<DeviceAuthenticationException>(async () => await Decode("line-fake\nline-fake"));
		}
	}
}
