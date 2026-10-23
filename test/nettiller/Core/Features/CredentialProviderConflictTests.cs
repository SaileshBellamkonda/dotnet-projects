// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// Tests of what the feature log does with the credential providers that the verbs select: a credential domain has one provider and the domains select independently, so a second selection in one domain replaces the first
/// with information, and a selection in another domain is no clash.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CredentialProviderConflictTests
{
	private const string CONTOSO = "Contoso.NetTiller.Vault";

	private const string REPLACED_TEXT = "The selection replaced an earlier selection of the same builder.";

	private const string REPLACED_OTHER_OWNER_TEXT = "The selection replaced an earlier selection of the same builder that another package made.";

	private static List<FeatureFinding> ProviderFindings(IServiceCollection services) =>
		[.. FeatureLog.For(services).Findings.Where(static finding => finding.Seam == FeatureSeams.CREDENTIAL_PROVIDER)];

	/// <summary>
	/// Verifies that selecting a credential provider records it for the credential domain of the builder, under the owner of NetTiller.Core, with the name of the type as the key and no finding.
	/// </summary>
	[Fact]
	public void UseCredentialProvider_Once_RecordsTheSelectionForTheDomain()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithoutDefaultRecords(serviceKey: "lab").UseCredentialProvider<FirstProvider>();

		// Assert
		FeatureRecord record = Assert.Single(FeatureLog.For(services).History);
		Assert.Equal(new FeatureRecord(FeatureSeams.CREDENTIAL_PROVIDER, "FirstProvider", FeatureAction.Selected, FeatureScope.Domain, "lab", FeatureOwners.CORE), record);
		Assert.Empty(ProviderFindings(services));
	}

	/// <summary>
	/// Verifies that a second selection in the same domain replaces the first with information and not a problem: the provider is exclusive in its domain, and the last selection is the one in force.
	/// </summary>
	[Fact]
	public void UseCredentialProvider_TwiceInOneDomain_ReplacesTheFirst_WithInformation()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithoutDefaultRecords().UseCredentialProvider<FirstProvider>().UseCredentialProvider<SecondProvider>();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		FeatureFinding finding = Assert.Single(ProviderFindings(services));
		Assert.Equal(new FeatureFinding(FeatureSeams.CREDENTIAL_PROVIDER, "SecondProvider", null, FeatureSeverity.Information, REPLACED_TEXT, FeatureOwners.CORE), finding);
		FeatureRecord inForce = Assert.Single(provider.GetRequiredService<FeatureCatalog>().Effective);
		Assert.Equal("SecondProvider", inForce.Key);
		Assert.Equal(FeatureAction.Replaced, provider.GetRequiredService<FeatureCatalog>().History[1].Action);
		_ = provider.GetRequiredService<IOptions<NetTillerOptions>>().Value;
	}

	/// <summary>
	/// Verifies that the domains select independently: a provider in each of two domains, and a second one in one of them, leave the other domain alone and are not a problem.
	/// </summary>
	[Fact]
	public void UseCredentialProvider_InTwoDomains_LeavesEachDomainsProviderAlone()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithoutDefaultRecords().UseCredentialProvider<FirstProvider>();
		_ = services.AddNetTillerWithoutDefaultRecords(serviceKey: "lab").UseCredentialProvider<SecondProvider>().UseCredentialProvider<FirstProvider>();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();
		Assert.True(catalog.Has(FeatureSeams.CREDENTIAL_PROVIDER, "FirstProvider"));
		Assert.False(catalog.Has(FeatureSeams.CREDENTIAL_PROVIDER, "SecondProvider"));
		Assert.True(catalog.Has(FeatureSeams.CREDENTIAL_PROVIDER, "FirstProvider", "lab"));
		Assert.False(catalog.Has(FeatureSeams.CREDENTIAL_PROVIDER, "SecondProvider", "lab"));
		Assert.All(ProviderFindings(services), static finding => Assert.Equal(FeatureSeverity.Information, finding.Severity));
		Assert.Equal("lab", Assert.Single(ProviderFindings(services)).Domain);
		_ = provider.GetRequiredService<IOptions<NetTillerOptions>>().Value;
		_ = provider.GetRequiredService<IOptionsMonitor<NetTillerOptions>>().Get("lab");
	}

	/// <summary>
	/// Verifies that the verb of another package that selects its own provider in a domain that has one replaces it with information that names another package, and that the options still validate.
	/// </summary>
	[Fact]
	public void UseCredentialProvider_ReplacedByAnotherPackageInOneDomain_IsInformationNamingAnotherPackage()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords().UseCredentialProvider<FirstProvider>();

		// Act
		FeatureOperations.Select(builder, CONTOSO, FeatureSeams.CREDENTIAL_PROVIDER, "vault", FeatureScope.Domain);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		FeatureFinding finding = Assert.Single(ProviderFindings(services));
		Assert.Equal(new FeatureFinding(FeatureSeams.CREDENTIAL_PROVIDER, "vault", null, FeatureSeverity.Information, REPLACED_OTHER_OWNER_TEXT, CONTOSO), finding);
		_ = provider.GetRequiredService<IOptions<NetTillerOptions>>().Value;
	}

	/// <summary>
	/// Verifies that the selection is recorded after the registration it describes: the provider is the one the container resolves for the domain.
	/// </summary>
	[Fact]
	public void UseCredentialProvider_RegistersTheProviderThatTheRecordNames()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithoutDefaultRecords().UseCredentialProvider<FirstProvider>().UseCredentialProvider<SecondProvider>();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		_ = Assert.IsType<SecondProvider>(provider.GetRequiredService<IDeviceCredentialProvider>());
		Assert.Equal("SecondProvider", Assert.Single(provider.GetRequiredService<FeatureCatalog>().Effective).Key);
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Instantiated by the dependency injection container under test.")]
	private sealed class FirstProvider : IDeviceCredentialProvider
	{
		public ValueTask<DeviceCredentials?> GetCredentialsAsync(DeviceTarget target, CancellationToken cancellationToken = default) => ValueTask.FromResult<DeviceCredentials?>(null);
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Instantiated by the dependency injection container under test.")]
	private sealed class SecondProvider : IDeviceCredentialProvider
	{
		public ValueTask<DeviceCredentials?> GetCredentialsAsync(DeviceTarget target, CancellationToken cancellationToken = default) => ValueTask.FromResult<DeviceCredentials?>(null);
	}
}
