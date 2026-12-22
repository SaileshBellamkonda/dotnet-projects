// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Protocol.Doubles;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Protocol.Features;

/// <summary>
/// Selecting the one implementation of an exclusive seam.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Trait("Category", "Pending")]
public sealed class FeatureSelectionTests
{
	[Fact]
	[Trait("Case", "TC-FEAT-013")]
	public void Use_AnExclusiveSeam_LeavesOnlyThatImplementation()
	{
		ServiceCollection services = new();
		FakeHostKeyVerifier verifier = new();
		services.AddSsh().ConfigureAuthentication(scope => scope.UseHostKeyVerifier(TestHost.OWNER, verifier));
		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Same(verifier, Assert.Single(provider.GetServices<ISshHostKeyVerifier>()));
	}

	[Fact]
	[Trait("Case", "TC-FEAT-014")]
	public void Use_Twice_PutsTheLaterOneInForceAndRecordsTheReplacement()
	{
		ServiceCollection services = new();
		FakeSigner later = new();
		services.AddSsh().ConfigureAuthentication(scope => scope
			.UseSigner(TestHost.OWNER, new FakeSigner())
			.UseSigner(TestHost.OWNER, later));
		using ServiceProvider provider = services.BuildServiceProvider();

		TestHost.Start(provider);

		Assert.Same(later, Assert.Single(provider.GetServices<ISshSigner>()));
		SshFeatureFinding finding = Assert.Single(TestHost.Catalog(provider).Findings, entry => entry.Seam == SshFeatureSeams.SIGNER);
		Assert.Equal(SshFeatureSeverity.Information, finding.Severity);
	}

	[Fact]
	[Trait("Case", "TC-FEAT-015")]
	public void Use_FromTwoBuildersForAContainerWideSeam_StopsTheHost()
	{
		ServiceCollection services = new();
		services.AddSsh("one").ConfigureTransport(scope => scope.UseCarrierConnector(TestHost.OWNER, new FakeCarrierConnector()));
		services.AddSsh("two").ConfigureTransport(scope => scope.UseCarrierConnector(TestHost.OWNER, new FakeCarrierConnector()));
		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Throws<OptionsValidationException>(() => TestHost.Start(provider));
		Assert.Contains(TestHost.Catalog(provider).OpenProblems, problem => problem.Seam == SshFeatureSeams.CARRIER_CONNECTOR);
	}
}
