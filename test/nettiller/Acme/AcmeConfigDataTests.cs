// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Acme;

/// <summary>
/// The scenarios of the configuration data that a package outside NetTiller contributes: the config family of its platform and the switches to its families, its volatile-line rules, its secret-line rule and its stateful secret-line rule,
/// all through the public verbs of NetTiller.Core, which this assembly can call without an <c>InternalsVisibleTo</c> grant. Each scenario reads what a client makes of a scripted device, or what the normalizer of the container makes of a text, and
/// compares it with fixed text; a second host without the package is the control.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AcmeConfigDataTests
{
	private const string FULL_TEXT = "hostname lab1\r\nacme-heartbeat 1001\r\nacme-edge-stamp 7001\r\nacme-seal zq81vv\r\nsection vault\r\n  entry alpha\r\nsection plain\r\n  entry beta";

	private const string FULL_TEXT_LF = "hostname lab1\nacme-heartbeat 1001\nacme-edge-stamp 7001\nacme-seal zq81vv\nsection vault\n  entry alpha\nsection plain\n  entry beta";

	private const string OPEN_VAULT_TEXT = "hostname lab1\r\nsection vault\r\n  entry alpha\r\nsection vault";

	private const string ENTRY_FIRST_TEXT = "  entry gamma\r\nhostname lab2";

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static AcmeConfigHost HostWithThePackage() => new(static drivers => drivers.AddAcmeDrivers());

	private static AcmeConfigHost HostWithTheDriverOnly() => new(static drivers => drivers.AddDriver(AcmePlatform.Descriptor, static () => new AcmeDriver()));

	#region The package registered

	/// <summary>
	/// Verifies that with the package registered the hash of a configuration leaves out the line of its volatile-line rule, that the snapshot text masks the secret of its secret-line rule and the entry of its stateful rule inside
	/// the vault block only, and that the hash still covers the unredacted text.
	/// </summary>
	[Fact]
	public async Task GetConfigAsync_WithThePackage_HashesWithoutItsVolatileLineAndMasksItsSecrets()
	{
		// Arrange
		await using AcmeConfigHost host = HostWithThePackage();

		// Act
		ConfigSnapshot snapshot = await host.ReadAsync(FULL_TEXT, Ct);

		// Assert
		Assert.Equal(ConfigHash.Compute("hostname lab1\nacme-edge-stamp 7001\nacme-seal zq81vv\nsection vault\n  entry alpha\nsection plain\n  entry beta"), snapshot.Sha256);
		Assert.Equal("hostname lab1\nacme-heartbeat 1001\nacme-edge-stamp 7001\nacme-seal <redacted>\nsection vault\n  entry <redacted>\nsection plain\n  entry beta", snapshot.Text.ReplaceLineEndings("\n").TrimEnd());
	}

	/// <summary>
	/// Verifies that the stateful rule keeps its state within one redaction call: a text that ends inside the vault block does not make the entry that starts the next text a secret, on the same client.
	/// </summary>
	[Fact]
	public async Task GetConfigAsync_ForTwoTexts_KeepsTheStateOfTheStatefulRuleWithinEachCall()
	{
		// Arrange
		await using AcmeConfigHost host = HostWithThePackage();

		// Act
		ConfigSnapshot first = await host.ReadAsync(OPEN_VAULT_TEXT, Ct);
		ConfigSnapshot second = await host.ReadAsync(ENTRY_FIRST_TEXT, Ct);

		// Assert
		Assert.Equal("hostname lab1\nsection vault\n  entry <redacted>\nsection vault", first.Text.ReplaceLineEndings("\n").TrimEnd());
		Assert.Equal("  entry gamma\nhostname lab2", second.Text.ReplaceLineEndings("\n").TrimEnd());
	}

	/// <summary>
	/// Verifies that each device type resolves to the family the package gave it, and that the rule of a family reaches the device types of that family and the device types that nothing names, and no other: the platform of the package,
	/// a name that is switched, the same name with other letter case and white space around it, a name with the prefix that is switched, a name that nothing names, and a platform of the library.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	/// <param name="expected">The text the normalizer of the container leaves for it.</param>
	[Theory]
	[InlineData("acme_cli", "acme-edge-stamp 2\nplain line")]
	[InlineData("acme_legacy", "acme-heartbeat 1\nplain line")]
	[InlineData(" ACME_LEGACY ", "acme-heartbeat 1\nplain line")]
	[InlineData("acme_edge_probe", "acme-heartbeat 1\nplain line")]
	[InlineData("acme_unlisted", "plain line")]
	[InlineData("linux", "acme-heartbeat 1\nacme-edge-stamp 2\nplain line")]
	public async Task Normalize_ForTheDeviceTypesOfThePackage_AppliesTheRulesOfTheFamilyEachResolvesTo(string deviceType, string expected)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(deviceType);
		ArgumentNullException.ThrowIfNull(expected);
		await using AcmeConfigHost host = HostWithThePackage();

		// Act
		string normalized = host.Normalizer.Normalize("acme-heartbeat 1\nacme-edge-stamp 2\nplain line", deviceType);

		// Assert
		Assert.Equal(expected, normalized);
	}

	#endregion

	#region The package not registered

	/// <summary>
	/// Verifies that the same text and the same device type, on a host that has the driver of the package and none of its configuration data, keep the volatile line in the hash and the secrets in the snapshot text.
	/// </summary>
	[Fact]
	public async Task GetConfigAsync_WithoutThePackageData_KeepsTheVolatileLineAndTheSecrets()
	{
		// Arrange
		await using AcmeConfigHost host = HostWithTheDriverOnly();

		// Act
		ConfigSnapshot snapshot = await host.ReadAsync(FULL_TEXT, Ct);

		// Assert
		Assert.Equal(ConfigHash.Compute(FULL_TEXT_LF), snapshot.Sha256);
		Assert.Equal(FULL_TEXT_LF, snapshot.Text.ReplaceLineEndings("\n").TrimEnd());
	}

	/// <summary>
	/// Verifies that a second host without the package is not affected by a host that has it, built and read before it: what the package contributes belongs to the container it was registered with.
	/// </summary>
	[Fact]
	public async Task GetConfigAsync_OnASecondHostWithoutThePackage_IsNotAffectedByTheFirst()
	{
		// Arrange
		await using AcmeConfigHost first = HostWithThePackage();
		ConfigSnapshot withPackage = await first.ReadAsync(FULL_TEXT, Ct);
		await using AcmeConfigHost second = HostWithTheDriverOnly();

		// Act
		ConfigSnapshot without = await second.ReadAsync(FULL_TEXT, Ct);
		string normalized = second.Normalizer.Normalize("acme-heartbeat 1\nacme-edge-stamp 2\nplain line", AcmePlatform.NAME);

		// Assert
		Assert.NotEqual(withPackage.Sha256, without.Sha256);
		Assert.Equal(ConfigHash.Compute(FULL_TEXT_LF), without.Sha256);
		Assert.Equal(FULL_TEXT_LF, without.Text.ReplaceLineEndings("\n").TrimEnd());
		Assert.Equal("acme-heartbeat 1\nacme-edge-stamp 2\nplain line", normalized);
	}

	#endregion
}
