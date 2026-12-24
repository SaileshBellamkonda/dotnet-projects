// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance.Workflow.Steps;

[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ComplianceStepDomainTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <summary>
	/// A device is reached only with the user, the password and the redaction settings of its own domain. The steps of
	/// another domain refuse it before any session is opened, and do not fall back to the default.
	/// </summary>
	[Theory]
	[InlineData(null, ComplianceStepHost.BRANCH)]
	[InlineData(ComplianceStepHost.BRANCH, null)]
	public async Task ScanAsync_OfADeviceOfAnotherDomain_IsRefusedAndOpensNoSession(string? stepDomain, string? deviceDomain)
	{
		await using ComplianceStepHost host = new([new(ComplianceStepHost.SOURCE, ComplianceStepHost.Entry("edge-1", deviceDomain))]);

		(StepFailureException failure, string _) = await ComplianceStepHost.FailureOfAsync(
			() => host.Steps(stepDomain).ScanAsync(new(ComplianceStepHost.SOURCE, "edge-1", "key") { CredentialDomain = deviceDomain }, Ct));
		_ = await ComplianceStepHost.FailureOfAsync(
			() => host.Steps(stepDomain).ReadBaselineAsync(new(ComplianceStepHost.SOURCE, "edge-1") { CredentialDomain = deviceDomain }, Ct));

		Assert.DoesNotContain(ComplianceStepHost.HostOf("edge-1"), failure.Message, StringComparison.OrdinalIgnoreCase);
		Assert.Empty(host.DefaultFleet.Sessions);
		Assert.Empty(host.BranchFleet.Sessions);
		Assert.Empty(await host.Archive().ListDevicesAsync(Ct));
		Assert.Empty(await host.Archive(ComplianceStepHost.BRANCH).ListDevicesAsync(Ct));
	}

	[Fact]
	public async Task ScanAsync_OfADeviceOfTheDomain_UsesItsUserPatternsArchiveAndSink()
	{
		await using ComplianceStepHost host = new(
		[
			new(ComplianceStepHost.SOURCE, ComplianceStepHost.Entry("edge-1"), ComplianceStepHost.Entry("edge-2", ComplianceStepHost.BRANCH)),
		]);

		_ = await host.Steps().ScanAsync(new(ComplianceStepHost.SOURCE, "edge-1", "key-1"), Ct);
		_ = await host.Steps(ComplianceStepHost.BRANCH).ScanAsync(
			new(ComplianceStepHost.SOURCE, "edge-2", "key-2") { CredentialDomain = ComplianceStepHost.BRANCH },
			Ct);

		Assert.Equal((ComplianceStepHost.HostOf("edge-1"), ComplianceStepHost.DEFAULT_USER), Assert.Single(host.DefaultFleet.Sessions));
		Assert.Equal((ComplianceStepHost.HostOf("edge-2"), ComplianceStepHost.BRANCH_USER), Assert.Single(host.BranchFleet.Sessions));
		Assert.Equal(["cmdb-edge-1"], await host.Archive().ListDevicesAsync(Ct));
		Assert.Equal(["cmdb-edge-2"], await host.Archive(ComplianceStepHost.BRANCH).ListDevicesAsync(Ct));
		ConfigArchiveVersion? branch = await host.Archive(ComplianceStepHost.BRANCH).GetLatestAsync("cmdb-edge-2", ConfigSource.Running, Ct);
		Assert.NotNull(branch);
		Assert.DoesNotContain(SampleConfiguration.BRANCH_TOKEN, branch.Entry.Text, StringComparison.Ordinal);
		Assert.Equal("key-1", Assert.Single(host.Sink().Published).Key);
		Assert.Equal("key-2", Assert.Single(host.Sink(ComplianceStepHost.BRANCH).Published).Key);
	}
}
