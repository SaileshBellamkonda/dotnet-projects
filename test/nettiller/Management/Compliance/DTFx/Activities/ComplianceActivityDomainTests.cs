// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance.DTFx.Activities;

[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ComplianceActivityDomainTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <summary>
	/// A device is reached only with the user, the password and the redaction settings of its own domain. The activities of
	/// another domain refuse it before any session is opened, and do not fall back to the default.
	/// </summary>
	[Theory]
	[InlineData(null, ComplianceActivityHost.BRANCH)]
	[InlineData(ComplianceActivityHost.BRANCH, null)]
	public async Task ScanAsync_OfADeviceOfAnotherDomain_IsRefusedAndOpensNoSession(string? activityDomain, string? deviceDomain)
	{
		await using ComplianceActivityHost host = new([new(ComplianceActivityHost.SOURCE, ComplianceActivityHost.Entry("edge-1", deviceDomain))]);

		(DurableTaskFailureException failure, string _) = await ComplianceActivityHost.FailureOfAsync(
			() => host.Activities(activityDomain).ScanAsync(new(ComplianceActivityHost.SOURCE, "edge-1", "key") { CredentialDomain = deviceDomain }));
		_ = await ComplianceActivityHost.FailureOfAsync(
			() => host.Activities(activityDomain).ReadBaselineAsync(new(ComplianceActivityHost.SOURCE, "edge-1") { CredentialDomain = deviceDomain }));

		Assert.DoesNotContain(ComplianceActivityHost.HostOf("edge-1"), failure.Message, StringComparison.OrdinalIgnoreCase);
		Assert.Empty(host.DefaultFleet.Sessions);
		Assert.Empty(host.BranchFleet.Sessions);
		Assert.Empty(await host.Archive().ListDevicesAsync(Ct));
		Assert.Empty(await host.Archive(ComplianceActivityHost.BRANCH).ListDevicesAsync(Ct));
	}

	[Fact]
	public async Task ScanAsync_OfADeviceOfTheDomain_UsesItsUserPatternsArchiveAndSink()
	{
		await using ComplianceActivityHost host = new(
		[
			new(ComplianceActivityHost.SOURCE, ComplianceActivityHost.Entry("edge-1"), ComplianceActivityHost.Entry("edge-2", ComplianceActivityHost.BRANCH)),
		]);

		_ = await host.Activities().ScanAsync(new(ComplianceActivityHost.SOURCE, "edge-1", "key-1"));
		_ = await host.Activities(ComplianceActivityHost.BRANCH).ScanAsync(
			new(ComplianceActivityHost.SOURCE, "edge-2", "key-2") { CredentialDomain = ComplianceActivityHost.BRANCH });

		Assert.Equal((ComplianceActivityHost.HostOf("edge-1"), ComplianceActivityHost.DEFAULT_USER), Assert.Single(host.DefaultFleet.Sessions));
		Assert.Equal((ComplianceActivityHost.HostOf("edge-2"), ComplianceActivityHost.BRANCH_USER), Assert.Single(host.BranchFleet.Sessions));
		Assert.Equal(["cmdb-edge-1"], await host.Archive().ListDevicesAsync(Ct));
		Assert.Equal(["cmdb-edge-2"], await host.Archive(ComplianceActivityHost.BRANCH).ListDevicesAsync(Ct));
		ConfigArchiveVersion? branch = await host.Archive(ComplianceActivityHost.BRANCH).GetLatestAsync("cmdb-edge-2", ConfigSource.Running, Ct);
		Assert.NotNull(branch);
		Assert.DoesNotContain(SampleConfiguration.BRANCH_TOKEN, branch.Entry.Text, StringComparison.Ordinal);
		Assert.Equal("key-1", Assert.Single(host.Sink().Published).Key);
		Assert.Equal("key-2", Assert.Single(host.Sink(ComplianceActivityHost.BRANCH).Published).Key);
	}
}
