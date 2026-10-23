// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// Tests of the checks on the drivers that the feature log makes: a driver key that a second owner claims is a problem, and so is a driver registry that the application registered when driver operations were recorded, because
/// the registry is used as it is and none of the operations applies to it.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DriverConflictTests
{
	private const string OWNER_A = "Contoso.NetTiller.Drivers.A";

	private const string OWNER_B = "Contoso.NetTiller.Drivers.B";

	private const string KEY = "acme-os";

	// The fixed texts, written out here so that a change of the wording is a deliberate change of this test.
	private const string ADDED_TEXT = "The item was added before by another package, so this call changed nothing. Add it from one package only.";

	private const string EVERY_DOMAIN_TEXT = "The call belongs to the whole container, so it applies to every credential domain, not only to the one of this builder.";

	private static string IgnoredMessage(int count) =>
		$"{count} driver operation(s) were recorded, but the DeviceDriverRegistry in this container was registered by the application and is used as it is, so none of them applies. Remove that registration, or build that registry with the same drivers.";

	private static List<FeatureFinding> DriverFindings(IServiceCollection services) =>
		[.. FeatureLog.For(services).Findings.Where(static finding => finding.Seam == FeatureSeams.DRIVER)];

	#region A driver key that a second owner claims

	/// <summary>
	/// Verifies that a driver key that two owners add is a problem with fixed text, named by the key and the owner that came second, and that the first owner's record stays in force.
	/// </summary>
	[Fact]
	public void AddDriver_ByASecondOwnerOnOneKey_ReportsAProblem()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithoutDefaultRecords();
		DriversBuilder scope = new(services, null);
		_ = FeatureOperations.Add(scope, OWNER_A, FeatureSeams.DRIVER, KEY, FeatureScope.Container);

		// Act
		bool added = FeatureOperations.Add(scope, OWNER_B, FeatureSeams.DRIVER, KEY, FeatureScope.Container);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.False(added);
		Assert.Equal(new FeatureFinding(FeatureSeams.DRIVER, KEY, null, FeatureSeverity.Problem, ADDED_TEXT, OWNER_B), Assert.Single(DriverFindings(services)));
		Assert.Equal(OWNER_A, Assert.Single(provider.GetRequiredService<FeatureCatalog>().Effective).Owner);
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<NetTillerOptions>>().Value);
		Assert.Equal([$"NetTiller feature problem on the seam 'driver' (key 'acme-os'): {ADDED_TEXT}"], failure.Failures);
	}

	/// <summary>
	/// Verifies that the claim is by key whichever builder makes it: the second owner on a key is a problem when it adds from a keyed builder, and the call, which changed nothing, has no other finding.
	/// </summary>
	[Fact]
	public void AddDriver_ByASecondOwnerFromAKeyedBuilder_ReportsTheProblemOnly()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithoutDefaultRecords();
		_ = FeatureOperations.Add(new DriversBuilder(services, null), OWNER_A, FeatureSeams.DRIVER, KEY, FeatureScope.Container);

		// Act
		_ = FeatureOperations.Add(new DriversBuilder(services, "lab"), OWNER_B, FeatureSeams.DRIVER, KEY, FeatureScope.Container);

		// Assert
		Assert.Equal(
			[
				new FeatureFinding(FeatureSeams.DRIVER, KEY, "lab", FeatureSeverity.Problem, ADDED_TEXT, OWNER_B),
			],
			DriverFindings(services));
	}

	/// <summary>
	/// Verifies that one owner that adds its driver again, or from another builder, is no second owner: the add is idempotent and nothing is reported.
	/// </summary>
	[Fact]
	public void AddDriver_BySameOwnerAgain_IsNotAProblem()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithoutDefaultRecords();
		_ = FeatureOperations.Add(new DriversBuilder(services, null), OWNER_A, FeatureSeams.DRIVER, KEY, FeatureScope.Container);

		// Act
		bool again = FeatureOperations.Add(new DriversBuilder(services, null), OWNER_A, FeatureSeams.DRIVER, "ACME-OS", FeatureScope.Container);
		bool fromKeyed = FeatureOperations.Add(new DriversBuilder(services, "lab"), OWNER_A, FeatureSeams.DRIVER, KEY, FeatureScope.Container);

		// Assert
		Assert.False(again);
		Assert.False(fromKeyed);
		Assert.Empty(DriverFindings(services));
		_ = Assert.Single(FeatureLog.For(services).History);
	}

	/// <summary>
	/// Verifies that a driver key that a keyed builder adds, with no other owner on it, is information that the call applies to every domain, and that a driver of another key is no clash.
	/// </summary>
	[Fact]
	public void AddDriver_FromAKeyedBuilder_IsInformationThatItAppliesToEveryDomain()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithoutDefaultRecords();
		_ = FeatureOperations.Add(new DriversBuilder(services, null), OWNER_A, FeatureSeams.DRIVER, "other-os", FeatureScope.Container);

		// Act
		_ = FeatureOperations.Add(new DriversBuilder(services, "lab"), OWNER_B, FeatureSeams.DRIVER, KEY, FeatureScope.Container);

		// Assert
		Assert.Equal(new FeatureFinding(FeatureSeams.DRIVER, KEY, "lab", FeatureSeverity.Information, EVERY_DOMAIN_TEXT, OWNER_B), Assert.Single(DriverFindings(services)));
		using ServiceProvider provider = services.BuildServiceProvider();
		_ = provider.GetRequiredService<IOptions<NetTillerOptions>>().Value;
	}

	#endregion

	#region A driver registry that the application registered

	/// <summary>
	/// Verifies that driver operations that were recorded are a problem when the application registered its own driver registry: the registry is used as it is, so none of the operations applies, and the message counts them.
	/// </summary>
	[Fact]
	public void Validate_WithAHostRegistryAndRecordedDriverOperations_FailsTheOptions()
	{
		// Arrange
		ServiceCollection services = new();
		services.AddSingleton(AllDrivers.Registry);
		_ = services.AddNetTillerWithoutDefaultRecords();
		DriversBuilder scope = new(services, null);
		_ = FeatureOperations.Add(scope, OWNER_A, FeatureSeams.DRIVER, KEY, FeatureScope.Container);
		_ = FeatureOperations.Add(scope, OWNER_A, FeatureSeams.DRIVER, "other-os", FeatureScope.Container);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<NetTillerOptions>>().Value);

		// Assert
		Assert.Equal([IgnoredMessage(2)], failure.Failures);
	}

	/// <summary>
	/// Verifies that a <c>ConfigureDrivers</c> callback is a recorded driver operation, because it runs at once and its verbs record themselves: with a registry of the application it is counted, together with the operations
	/// that were recorded another way.
	/// </summary>
	[Fact]
	public void Validate_WithAHostRegistryAndConfigureDrivers_CountsTheOperationsOfTheCallbacks()
	{
		// Arrange
		ServiceCollection onlyCallbacks = new();
		onlyCallbacks.AddSingleton(AllDrivers.Registry);
		_ = onlyCallbacks.AddNetTillerWithoutDefaultRecords().ConfigureDrivers(static drivers => _ = drivers.Add(OWNER_A, DriverScopes.Definition("acme_os")));
		ServiceCollection both = new();
		both.AddSingleton(AllDrivers.Registry);
		INetTillerBuilder builder = both.AddNetTillerWithoutDefaultRecords().ConfigureDrivers(static drivers => _ = drivers.Add(OWNER_A, DriverScopes.Definition("acme_os")));
		_ = builder.ConfigureDrivers(static drivers => _ = drivers.Add(OWNER_A, DriverScopes.Definition("beta_os")));
		_ = FeatureOperations.Add(new DriversBuilder(both, null), OWNER_A, FeatureSeams.DRIVER, KEY, FeatureScope.Container);
		using ServiceProvider oneProvider = onlyCallbacks.BuildServiceProvider();
		using ServiceProvider threeProvider = both.BuildServiceProvider();

		// Act
		OptionsValidationException one = Assert.Throws<OptionsValidationException>(() => oneProvider.GetRequiredService<IOptions<NetTillerOptions>>().Value);
		OptionsValidationException three = Assert.Throws<OptionsValidationException>(() => threeProvider.GetRequiredService<IOptions<NetTillerOptions>>().Value);

		// Assert
		Assert.Equal([IgnoredMessage(1)], one.Failures);
		Assert.Equal([IgnoredMessage(3)], three.Failures);
	}

	/// <summary>
	/// Verifies that the operations on the data attached to drivers count as driver operations, and that the operations on other seams do not.
	/// </summary>
	[Fact]
	public void Validate_WithAHostRegistry_CountsPlatformDataAndIgnoresOtherSeams()
	{
		// Arrange
		ServiceCollection services = new();
		services.AddSingleton(AllDrivers.Registry);
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords();
		_ = FeatureOperations.Add(builder, OWNER_A, FeatureSeams.PLATFORM_DATA, "acme-os-extension", FeatureScope.Container);
		_ = FeatureOperations.Add(builder, OWNER_A, FeatureSeams.GOVERNANCE, "acme-policy", FeatureScope.Container);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<NetTillerOptions>>().Value);

		// Assert
		Assert.Equal([IgnoredMessage(1)], failure.Failures);
	}

	/// <summary>
	/// Verifies that a host registry is not a problem while no driver operation was recorded: the application may register its own registry and use the other features.
	/// </summary>
	[Fact]
	public void Validate_WithAHostRegistryAndNoDriverOperations_Succeeds()
	{
		// Arrange
		ServiceCollection services = new();
		services.AddSingleton(AllDrivers.Registry);
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords();
		_ = FeatureOperations.Add(builder, OWNER_A, FeatureSeams.GOVERNANCE, "acme-policy", FeatureScope.Container);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act and Assert
		_ = provider.GetRequiredService<IOptions<NetTillerOptions>>().Value;
	}

	/// <summary>
	/// Verifies that driver operations are not a problem when NetTiller builds the registry: the registry of the container is the one the operations are meant for.
	/// </summary>
	[Fact]
	public void Validate_WithoutAHostRegistry_AndRecordedDriverOperations_Succeeds()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords();
		_ = FeatureOperations.Add(new DriversBuilder(services, null), OWNER_A, FeatureSeams.DRIVER, KEY, FeatureScope.Container);
		_ = builder.ConfigureDrivers(static drivers => _ = drivers.Add(OWNER_A, DriverScopes.Definition("acme_os")));
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act and Assert
		_ = provider.GetRequiredService<IOptions<NetTillerOptions>>().Value;
		_ = provider.GetRequiredService<DeviceDriverRegistry>();
	}

	/// <summary>
	/// Verifies that a registry that the application registered after <c>AddNetTiller</c>, replacing the one NetTiller would build, is found too.
	/// </summary>
	[Fact]
	public void Validate_WithAHostRegistryRegisteredAfterAddNetTiller_FailsTheOptions()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords();
		_ = FeatureOperations.Add(new DriversBuilder(services, null), OWNER_A, FeatureSeams.DRIVER, KEY, FeatureScope.Container);
		_ = builder.Services.Replace(ServiceDescriptor.Singleton(AllDrivers.Registry));
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<NetTillerOptions>>().Value);

		// Assert
		Assert.Equal([IgnoredMessage(1)], failure.Failures);
	}

	#endregion
}
