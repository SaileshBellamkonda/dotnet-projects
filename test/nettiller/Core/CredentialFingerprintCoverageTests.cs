// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the tests exercise the experimental credential members

using System.Reflection;

using GoldBull.NetTiller.Core.Connections;
using GoldBull.NetTiller.Core.Governance;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Pins the fingerprint of <see cref="DeviceCredentials"/> to every member of the record. A member that the fingerprint and the equality leave out would let one caller's request run on a pooled connection that another caller's
/// credentials opened, so each public property is either hashed or listed here as not a secret.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CredentialFingerprintCoverageTests
{
	// The members that may be left out of the fingerprint. It is empty: the user name is hashed too.
	private static readonly string[] _notSecret = [];

	private static PropertyInfo[] Members() => typeof(DeviceCredentials).GetProperties(BindingFlags.Public | BindingFlags.Instance);

	private static DeviceCredentials Full() => new("netops", "password-fake", "enable-fake", "key-fake", "passphrase-fake")
	{
		Token = "token-fake",
		ClientCertificatePem = "certificate-fake",
		ClientCertificateKeyPem = "certificate-key-fake",
		Additional = Bag(("alpha", "one-fake"), ("beta", "two-fake")),
	};

	private static Dictionary<string, string> Bag(params (string Key, string Value)[] entries) => entries.ToDictionary(static entry => entry.Key, static entry => entry.Value, StringComparer.Ordinal);

	// A copy of the full credentials in which one member has another value, set through reflection so that a member that is added later is covered without a change here.
	private static DeviceCredentials With(PropertyInfo member, object? value)
	{
		DeviceCredentials copy = Full() with { };
		member.SetValue(copy, value);
		return copy;
	}

	private static object Other(PropertyInfo member) => member.PropertyType switch
	{
		Type type when type == typeof(string) => "other-fake",
		Type type when type == typeof(IReadOnlyDictionary<string, string>) => Bag(("alpha", "one-fake")),
		_ => throw new InvalidOperationException($"The member {member.Name} has a type that this test does not know; decide how the fingerprint covers it."),
	};

	/// <summary>
	/// Verifies that a change of any member, or its absence, changes the fingerprint and the equality of the credentials.
	/// </summary>
	[Fact]
	public void EveryMember_IsPartOfTheFingerprintAndOfTheEquality()
	{
		// Arrange
		DeviceCredentials full = Full();
		string fingerprint = CredentialFingerprints.Of(full);

		// Act and Assert
		Assert.All(Members().Where(static member => !_notSecret.Contains(member.Name, StringComparer.Ordinal)), member =>
		{
			foreach (object? value in (object?[])[Other(member), null])
			{
				DeviceCredentials changed = With(member, value);
				Assert.True(fingerprint != CredentialFingerprints.Of(changed), $"{member.Name} is not part of the fingerprint.");
				Assert.True(full != changed, $"{member.Name} is not part of the equality.");
			}
		});
	}

	/// <summary>
	/// Verifies that each entry of the bag counts, by key and by value, and that the order of the entries does not.
	/// </summary>
	[Fact]
	public void TheBag_CountsEveryKeyAndValue_AndIgnoresTheOrder()
	{
		// Arrange
		DeviceCredentials first = new() { Additional = Bag(("alpha", "one-fake"), ("beta", "two-fake")) };
		DeviceCredentials reordered = new() { Additional = Bag(("beta", "two-fake"), ("alpha", "one-fake")) };
		Dictionary<string, string>[] different =
		[
			Bag(("alpha", "one-fake"), ("gamma", "two-fake")),
			Bag(("alpha", "one-fake"), ("beta", "three-fake")),
			Bag(("alpha", "two-fake"), ("beta", "one-fake")),
			Bag(("alpha", "one-fake")),
			Bag(("alph", "aone-fake"), ("beta", "two-fake")),
		];

		// Act and Assert
		Assert.Equal(first, reordered);
		Assert.Equal(first.GetHashCode(), reordered.GetHashCode());
		Assert.Equal(CredentialFingerprints.Of(first), CredentialFingerprints.Of(reordered));
		Assert.All(different, bag =>
		{
			DeviceCredentials other = new() { Additional = bag };
			Assert.NotEqual(first, other);
			Assert.NotEqual(CredentialFingerprints.Of(first), CredentialFingerprints.Of(other));
		});
	}

	/// <summary>
	/// Verifies that the bag is copied, so a later change of the source changes neither the credentials nor their fingerprint, and that an empty bag is the same as none.
	/// </summary>
	[Fact]
	public void TheBag_IsCopied_AndAnEmptyOneIsNone()
	{
		// Arrange
		Dictionary<string, string> source = Bag(("alpha", "one-fake"));
		DeviceCredentials credentials = new() { Additional = source };
		string fingerprint = CredentialFingerprints.Of(credentials);

		// Act
		source["alpha"] = "changed-fake";

		// Assert
		Assert.Equal("one-fake", credentials.Additional!["alpha"]);
		Assert.Equal(fingerprint, CredentialFingerprints.Of(credentials));
		Assert.Null(new DeviceCredentials { Additional = Bag() }.Additional);
		_ = Assert.Throws<ArgumentException>(() => new DeviceCredentials { Additional = Bag(("alpha", null!)) });
	}

	/// <summary>
	/// Verifies that a member that is missing and one that is empty differ, and that a value does not count the same in another member.
	/// </summary>
	[Fact]
	public void ANewMember_DiffersFromMissing_AndFromTheSameValueElsewhere()
	{
		// Arrange
		DeviceCredentials[] all =
		[
			new(),
			new() { Token = "" },
			new() { Token = "value-fake" },
			new() { ClientCertificatePem = "value-fake" },
			new() { ClientCertificateKeyPem = "value-fake" },
			new("value-fake"),
		];

		// Act and Assert
		Assert.Equal(all.Length, all.Select(CredentialFingerprints.Of).Distinct(StringComparer.Ordinal).Count());
	}

	/// <summary>
	/// Verifies that credentials without a new member fingerprint exactly as the command line does for the same values, so the lockout of a device counts both protocols together, and that a new member ends that.
	/// </summary>
	/// <param name="username">The user name, which the command line trims.</param>
	[Theory]
	[InlineData("netops")]
	[InlineData(" netops ")]
	[InlineData(null)]
	public void LegacyCredentials_FingerprintAsTheCommandLineDoes(string? username)
	{
		// Arrange
		DeviceCredentials credentials = new(username, "password-fake", "enable-fake", "key-fake", "passphrase-fake");
		ResolvedDevice device = new("h.example.com", 22, "cisco_ios", TransportDescriptor.ForSshLike(), null, "h.example.com:22");
		DeviceConnectionOptions connection = new()
		{
			Host = device.Host,
			Port = device.Port,
			DeviceType = device.DeviceType,
			Username = username?.Trim(),
			Password = credentials.Password,
			PrivilegedModeSecret = credentials.PrivilegedModeSecret,
			PrivateKey = credentials.PrivateKey,
			PrivateKeyPassphrase = credentials.PrivateKeyPassphrase,
		};
		string commandLine = CredentialFingerprints.Of(device, connection);

		// Act and Assert
		Assert.Equal(commandLine, CredentialFingerprints.Of(credentials));
		Assert.NotEqual(commandLine, CredentialFingerprints.Of(credentials with { Token = "token-fake" }));
		Assert.NotEqual(commandLine, CredentialFingerprints.Of(credentials with { Additional = Bag(("alpha", "one-fake")) }));
	}
}
