// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Protocol.Doubles;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Protocol.Features;

/// <summary>
/// What the feature log lists, and that nothing is shared between containers or found without a verb.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Trait("Category", "Pending")]
public sealed class FeatureCatalogTests
{
	[Fact]
	[Trait("Case", "TC-FEAT-023")]
	public void Catalog_AfterAddsRemovalsAndAReplacement_ListsWhatIsInForceAndTheHistory()
	{
		ServiceCollection services = new();
		services.AddSsh()
			.ConfigureAlgorithms(scope => scope
				.AddCipher(TestHost.OWNER, new FakeCipher("one@example.com"))
				.AddCipher(TestHost.OTHER_OWNER, new FakeCipher("two@example.com"))
				.RemoveCipher(TestHost.OWNER, "one@example.com"))
			.ConfigureAuthentication(scope => scope
				.UseSigner(TestHost.OWNER, new FakeSigner())
				.UseSigner(TestHost.OTHER_OWNER, new FakeSigner()));
		using ServiceProvider provider = services.BuildServiceProvider();
		ISshFeatureCatalog catalog = TestHost.Catalog(provider);

		Assert.False(catalog.Has(SshFeatureSeams.CIPHER, "one@example.com"));
		Assert.True(catalog.Has(SshFeatureSeams.CIPHER, "two@example.com"));
		Assert.Single(catalog.Effective, record => record.Seam == SshFeatureSeams.SIGNER && record.Owner == TestHost.OTHER_OWNER);
		Assert.Equal(
			[SshFeatureAction.Added, SshFeatureAction.Added, SshFeatureAction.Removed, SshFeatureAction.Selected, SshFeatureAction.Replaced],
			catalog.History.Where(record => record.Owner is TestHost.OWNER or TestHost.OTHER_OWNER).Select(record => record.Action));
		Assert.Equal(SshSeamKind.Ordered, catalog.KindOf(SshFeatureSeams.CIPHER));
		Assert.Equal(SshSeamKind.Exclusive, catalog.KindOf(SshFeatureSeams.SIGNER));
	}

	[Fact]
	[Trait("Case", "TC-FEAT-024")]
	public void Containers_WithDifferentVerbs_DoNotSeeEachOthersFeatures()
	{
		ServiceCollection firstServices = new();
		firstServices.AddSsh().ConfigureAlgorithms(scope => scope.AddCipher(TestHost.OWNER, new FakeCipher("one@example.com")));
		ServiceCollection secondServices = new();
		secondServices.AddSsh().ConfigureAlgorithms(scope => scope.AddCipher(TestHost.OWNER, new FakeCipher("two@example.com")));
		using ServiceProvider first = firstServices.BuildServiceProvider();
		using ServiceProvider second = secondServices.BuildServiceProvider();

		Assert.DoesNotContain("two@example.com", TestHost.Registry(first).Ciphers.Names);
		Assert.DoesNotContain("one@example.com", TestHost.Registry(second).Ciphers.Names);
		Assert.False(TestHost.Catalog(second).Has(SshFeatureSeams.CIPHER, "one@example.com"));
	}

	[Fact]
	[Trait("Case", "TC-FEAT-039")]
	public void Package_WhoseVerbIsNotCalled_ContributesNothing()
	{
		ServiceCollection services = new();
		services.AddSsh();
		using ServiceProvider provider = services.BuildServiceProvider();

		// The test assembly holds consumer implementations; nothing may find and register them by itself.
		Assert.DoesNotContain(TestHost.Catalog(provider).Effective, record => record.Owner is TestHost.OWNER or TestHost.OTHER_OWNER);
		Assert.Empty(provider.GetServices<ISshAuditSink>());
		Assert.Empty(provider.GetServices<ISshSubsystem>());
	}
}
