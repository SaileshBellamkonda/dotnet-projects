// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the tests exercise the experimental credential members

using System.Text;

using GoldBull.NetTiller.Core.Telemetry;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests that the members that <see cref="DeviceCredentials"/> gained for endpoints reach neither a printed record nor a masked text.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceCredentialsRedactionTests
{
	private const string CERTIFICATE = "-----BEGIN CERTIFICATE-----\nQ0VSVC1GQUtFLUxJTkUtT05F\nQ0VSVC1GQUtFLUxJTkUtVFdP\n-----END CERTIFICATE-----\n";

	private const string CERTIFICATE_KEY = "-----BEGIN PRIVATE KEY-----\nS0VZLUZBS0UtTElORS1PTkU=\n-----END PRIVATE KEY-----\n";

	private static DeviceCredentials Full() => new("netops")
	{
		Token = "token-fake-0001",
		ClientCertificatePem = CERTIFICATE,
		ClientCertificateKeyPem = CERTIFICATE_KEY,
		Additional = new Dictionary<string, string> { ["community"] = "community-fake-0001" },
	};

	/// <summary>
	/// Verifies that neither the printed record nor an exception that carries it holds a member.
	/// </summary>
	[Fact]
	public void ToString_PrintsNoMember()
	{
		// Arrange
		DeviceCredentials credentials = Full();

		// Act
		string printed = $"{credentials}|{new InvalidOperationException($"Refused: {credentials}").Message}";

		// Assert
		Assert.Equal("DeviceCredentials { redacted }|Refused: DeviceCredentials { redacted }", printed);
	}

	/// <summary>
	/// Verifies that the masker of the credentials removes each new member from a log line, a PEM also line by line.
	/// </summary>
	/// <param name="secret">The text that must not stay.</param>
	[Theory]
	[InlineData("token-fake-0001")]
	[InlineData(CERTIFICATE)]
	[InlineData("Q0VSVC1GQUtFLUxJTkUtVFdP")]
	[InlineData("S0VZLUZBS0UtTElORS1PTkU=")]
	[InlineData("community-fake-0001")]
	public void Masker_OfTheCredentials_RemovesEveryNewMember(string secret)
	{
		// Arrange
		SecretMasker masker = SecretMasker.ForCredentials(Full());

		// Act
		string masked = masker.Mask($"sent {secret} to the device");

		// Assert
		Assert.DoesNotContain(secret, masked, StringComparison.Ordinal);
		Assert.StartsWith("sent ", masked, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the masker also holds the secrets that the command line knows.
	/// </summary>
	[Fact]
	public void Masker_OfTheCredentials_RemovesTheEarlierMembers()
	{
		// Arrange
		SecretMasker masker = SecretMasker.ForCredentials(new DeviceCredentials("netops", "password-fake", "enable-fake", "private-key-fake", "passphrase-fake"));

		// Act
		string masked = masker.Mask("password-fake enable-fake private-key-fake passphrase-fake");

		// Assert
		Assert.DoesNotContain("fake", masked, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the masker removes the form in which a user name and a password travel in basic authentication (RFC 7617 section 2), for the credentials alone and for a call of a domain.
	/// </summary>
	/// <param name="password">The password, also one beyond ASCII, which is encoded as UTF-8.</param>
	[Theory]
	[InlineData("password-fake-0001")]
	[InlineData("p\u00e4ssword-fake")]
	public void Masker_OfAUserNameAndPassword_RemovesTheirBasicForm(string password)
	{
		// Arrange
		string basic = Convert.ToBase64String(Encoding.UTF8.GetBytes($"netops:{password}"));
		DeviceCredentials credentials = new("netops", password);

		// Act
		string[] masked =
		[
			SecretMasker.ForCredentials(credentials).Mask($"Authorization: Basic {basic}"),
			SecretMasker.ForCall(new NetTillerOptions(), [], credentials).Mask($"Authorization: Basic {basic}"),
		];

		// Assert
		Assert.All(masked, text =>
		{
			Assert.DoesNotContain(basic, text, StringComparison.Ordinal);
			Assert.StartsWith("Authorization: Basic ", text, StringComparison.Ordinal);
		});
	}

	/// <summary>
	/// Verifies that no basic form is made up where there is no pair: without a user name or without a password, the text of one half stays.
	/// </summary>
	/// <param name="username">The user name.</param>
	/// <param name="password">The password.</param>
	/// <param name="pair">The pair that the missing half would form as an empty text.</param>
	[Theory]
	[InlineData("netops-fake", null, "netops-fake:")]
	[InlineData("netops-fake", "", "netops-fake:")]
	[InlineData(null, "password-fake-0001", ":password-fake-0001")]
	[InlineData("", "password-fake-0001", ":password-fake-0001")]
	public void Masker_WithoutAPair_AddsNoBasicForm(string? username, string? password, string pair)
	{
		// Arrange
		string basic = Convert.ToBase64String(Encoding.UTF8.GetBytes(pair));

		// Act
		string masked = SecretMasker.ForCredentials(new(username, password)).Mask(basic);

		// Assert
		Assert.Equal(basic, masked);
	}
}
