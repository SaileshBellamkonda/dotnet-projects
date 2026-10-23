// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// Tests of what the driver model lists of the data attached to the drivers (the aliases, the platform extensions and the detection signatures), each entry with its owner, and of how it finds a detection signature
/// by the platform it was attached to.
/// </summary>
/// <remarks>The lists are what the verbs recorded under the name of the driver (an alias or a transport suffix of the name given to the verb is resolved), so the tests show the recording of the verbs and not the type of the list.</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DriverModelSnapshotTests
{
	private const string CORE = "GoldBull.NetTiller.Core";

	private const string FIRST_KEY = "acme.first";

	private static readonly DetectionSignature _signature = new() { Command = "show version", Pattern = "Acme OS", Priority = 90 };

	private static DriverModel ModelOf(IServiceCollection services) => DriverModel.Find(services) ?? throw new InvalidOperationException("No driver verb was called on the services.");

	/// <summary>
	/// Verifies that the aliases that were added by name are listed in the order they were added, each with the key it was added for as it was given, the driver it belonged to, and the package that added it.
	/// </summary>
	[Fact]
	public void Aliases_AfterTheAliasVerbs_ListEachAliasWithItsTargetAndItsOwner()
	{
		// Arrange
		ServiceCollection services = DriverScopes.Configure(static drivers => drivers
			.Add(DriverScopes.OWNER, DriverScopes.Definition("acme_os", "Acme", "acme_old"))
			.AddAlias("lab_acme", "acme_os")
			.AddAlias("lab_old", "acme_old"));

		// Act
		IReadOnlyList<DriverModel.AliasEntry> aliases = ModelOf(services).Aliases;

		// Assert
		Assert.Equal(
			[
				new DriverModel.AliasEntry("lab_acme", "acme_os", "acme_os", CORE),
				new DriverModel.AliasEntry("lab_old", "acme_old", "acme_os", CORE),
			],
			aliases);
	}

	/// <summary>
	/// Verifies that the platform extensions that were attached by name are listed in the order they were attached, with the platform as the name of its driver, two keys of one platform listed apart, and that the removal of an
	/// entry the description of a platform holds is listed too, as an attachment without an extension.
	/// </summary>
	[Fact]
	public void Extensions_AfterAttachAndRemoveVerbs_ListTheAttachmentsRemovalsIncluded()
	{
		// Arrange
		StubExtension attached = new(FIRST_KEY, "attached");
		StubExtension second = new("acme.second", "second");
		PlatformDescriptor own = new PlatformDescriptor { Name = "acme_os" }.WithExtension(new StubExtension(FIRST_KEY, "own"));
		DriverDefinition definition = new("Acme", own, static platform => new DescriptorDriver(platform));
		ServiceCollection services = DriverScopes.Configure(drivers => drivers
			.Add(DriverScopes.OWNER, definition)
			.Add(DriverScopes.OWNER, DriverScopes.Definition("beta_os", "Acme", "beta_old"))
			.AddPlatformExtension("beta_old", attached)
			.AddPlatformExtension("beta_os", second)
			.RemovePlatformExtension("acme_os", FIRST_KEY));

		// Act
		IReadOnlyList<DriverModel.ExtensionEntry> extensions = ModelOf(services).Extensions;

		// Assert
		Assert.Equal(
			[
				new DriverModel.ExtensionEntry("beta_os", FIRST_KEY, attached, CORE),
				new DriverModel.ExtensionEntry("beta_os", "acme.second", second, CORE),
				new DriverModel.ExtensionEntry("acme_os", FIRST_KEY, null, CORE),
			],
			extensions);
	}

	/// <summary>
	/// Verifies that the detection signatures that were attached by name are listed in the order they were attached, with the platform as the name of its driver, whatever alias or transport suffix the verb was given.
	/// </summary>
	[Fact]
	public void Signatures_AfterTheSignatureVerb_ListTheAttachmentsUnderTheNameOfTheDriver()
	{
		// Arrange
		DetectionSignature other = new() { Command = "show version", Pattern = "Other OS" };
		ServiceCollection services = DriverScopes.Configure(drivers => drivers
			.Add(DriverScopes.OWNER, DriverScopes.Definition("acme_os", "Acme", "acme_old"))
			.Add(DriverScopes.OWNER, DriverScopes.Definition("beta_os"))
			.AddDetectionSignature("acme_old", _signature)
			.AddDetectionSignature("beta_os", other));

		// Act
		IReadOnlyList<DriverModel.SignatureEntry> signatures = ModelOf(services).Signatures;

		// Assert
		Assert.Equal(
			[
				new DriverModel.SignatureEntry("acme_os", _signature, CORE),
				new DriverModel.SignatureEntry("beta_os", other, CORE),
			],
			signatures);
	}

	/// <summary>
	/// Verifies that a signature is found by the platform it was attached to (whatever the case of the name) and by its value: another platform does not find it, and neither does another signature of the platform that
	/// holds one.
	/// </summary>
	[Fact]
	public void FindSignature_ByPlatformAndValue_FindsOnlyTheEqualSignatureOfThatPlatform()
	{
		// Arrange
		ServiceCollection services = DriverScopes.Configure(static drivers => drivers
			.Add(DriverScopes.OWNER, DriverScopes.Definition("acme_os"))
			.Add(DriverScopes.OWNER, DriverScopes.Definition("beta_os"))
			.AddDetectionSignature("acme_os", _signature));
		DriverModel model = ModelOf(services);
		DetectionSignature equal = new() { Command = "show version", Pattern = "Acme OS", Priority = 90 };
		DetectionSignature different = new() { Command = "show version", Pattern = "Acme OS", Priority = 10 };

		// Act
		DriverModel.SignatureEntry? found = model.FindSignature("ACME_OS", equal);
		DriverModel.SignatureEntry? otherPlatform = model.FindSignature("beta_os", _signature);
		DriverModel.SignatureEntry? otherSignature = model.FindSignature("acme_os", different);

		// Assert
		Assert.NotNull(found);
		Assert.Equal(new DriverModel.SignatureEntry("acme_os", _signature, CORE), found);
		Assert.Null(otherPlatform);
		Assert.Null(otherSignature);
	}

	/// <summary>
	/// Verifies that the same signature attached to two platforms is held once for each, and that removing it from one platform leaves the other's: the signature is attached to a platform, not to a value.
	/// </summary>
	[Fact]
	public void RemoveDetectionSignature_OfOnePlatform_LeavesTheSameSignatureOfAnotherPlatform()
	{
		// Arrange
		ServiceCollection services = DriverScopes.Configure(static drivers => drivers
			.Add(DriverScopes.OWNER, DriverScopes.Definition("acme_os"))
			.Add(DriverScopes.OWNER, DriverScopes.Definition("beta_os"))
			.AddDetectionSignature("acme_os", _signature)
			.AddDetectionSignature("beta_os", _signature)
			.RemoveDetectionSignature("beta_os", _signature));

		// Act
		DeviceDriverRegistry registry = DriverScopes.RegistryOf(services);

		// Assert
		Assert.Contains(_signature, DriverScopes.Read(registry, "acme_os").Detection);
		Assert.DoesNotContain(_signature, DriverScopes.Read(registry, "beta_os").Detection);
		Assert.Equal("acme_os", Assert.Single(ModelOf(services).Signatures).Platform);
		Assert.Empty(DriverScopes.CatalogOf(services).Findings);
	}
}
