// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Hosting;

namespace GoldBull.NetTiller.Resilience;

public sealed partial class ConnectRetryVerbTests
{
	/// <summary>
	/// Verifies that an update after the selection changes the options the policy is built over, is recorded as an update of the policy of the package under its owner, and is not a problem.
	/// </summary>
	[Fact]
	public void UpdateConnectRetry_AfterTheSelection_ChangesTheOptionsAndRecordsTheUpdate()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers(Domain).UseConnectRetryPolicy().UpdateConnectRetry(static options => options.MaxAttempts = 3);
		ServiceProvider provider = Build(services);

		// Act
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();
		IConnectRetryPolicy policy = provider.GetRequiredService<IConnectRetryPolicy>();

		// Assert
		Assert.Equal(3, policy.MaxAttempts);
		Assert.Empty(catalog.Findings);
		Assert.Equal(
			[
				new FeatureRecord(FeatureSeams.CONNECT_RETRY_POLICY, "ConnectRetryPolicy", FeatureAction.Selected, FeatureScope.Domain, null, PACKAGE),
				new FeatureRecord(FeatureSeams.CONNECT_RETRY_POLICY, "ConnectRetryPolicy", FeatureAction.Updated, FeatureScope.Domain, null, PACKAGE),
			],
			RetryRecords(catalog.History));
	}

	/// <summary>
	/// Verifies that an update from a keyed builder changes the options of that credential domain only.
	/// </summary>
	[Fact]
	public void UpdateConnectRetry_OnAKeyedBuilder_ChangesThatDomainOnly()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers(Domain).UseConnectRetryPolicy();
		_ = services.AddNetTiller(Domain, "lab").UseConnectRetryPolicy().UpdateConnectRetry(static options => options.MaxAttempts = 5);
		ServiceProvider provider = Build(services);

		// Act
		IOptionsMonitor<ConnectRetryOptions> options = provider.GetRequiredService<IOptionsMonitor<ConnectRetryOptions>>();

		// Assert
		Assert.Equal(5, options.Get("lab").MaxAttempts);
		Assert.Equal(1, options.CurrentValue.MaxAttempts);
		Assert.Equal(5, provider.GetRequiredKeyedService<IConnectRetryPolicy>("lab").MaxAttempts);
		Assert.Equal(1, provider.GetRequiredService<IConnectRetryPolicy>().MaxAttempts);
		FeatureRecord update = Assert.Single(RetryRecords(provider.GetRequiredService<FeatureCatalog>().History), static record => record.Action == FeatureAction.Updated);
		Assert.Equal("lab", update.Domain);
	}

	/// <summary>
	/// Verifies that an update of a domain that has not selected the policy of the package is a problem of the feature log, because nothing would read the options, and that the options are still changed for a later selection. The finding says
	/// that they were changed, and no update is recorded.
	/// </summary>
	[Fact]
	public void UpdateConnectRetry_WithoutTheSelection_RecordsAProblem()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers(Domain).UpdateConnectRetry(static options => options.MaxAttempts = 3);
		ServiceProvider provider = Build(services);

		// Act
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();
		FeatureFinding finding = Assert.Single(catalog.Findings);

		// Assert
		Assert.Equal(FeatureSeverity.Problem, finding.Severity);
		Assert.Equal(NOT_SELECTED, finding.Text);
		Assert.Equal(FeatureSeams.CONNECT_RETRY_POLICY, finding.Seam);
		Assert.Equal("ConnectRetryPolicy", finding.Key);
		Assert.Equal(PACKAGE, finding.Owner);
		Assert.DoesNotContain(RetryRecords(catalog.History), static record => record.Action == FeatureAction.Updated);
		Assert.Equal(3, provider.GetRequiredService<IOptionsMonitor<ConnectRetryOptions>>().CurrentValue.MaxAttempts);
		Assert.IsNotType<ConnectRetryPolicy>(provider.GetRequiredService<IConnectRetryPolicy>());
	}

	/// <summary>
	/// Verifies that the selection of one credential domain does not serve another: an update from a keyed builder whose domain selected nothing is a problem of that domain, while the options of that domain alone are changed.
	/// </summary>
	[Fact]
	public void UpdateConnectRetry_OnAKeyedBuilderWithoutItsOwnSelection_RecordsAProblemOfThatDomain()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers(Domain).UseConnectRetryPolicy();
		_ = services.AddNetTiller(Domain, "lab").UpdateConnectRetry(static options => options.MaxAttempts = 5);
		ServiceProvider provider = Build(services);

		// Act
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();
		FeatureFinding finding = Assert.Single(catalog.Findings);
		IOptionsMonitor<ConnectRetryOptions> options = provider.GetRequiredService<IOptionsMonitor<ConnectRetryOptions>>();

		// Assert
		Assert.Equal(NOT_SELECTED, finding.Text);
		Assert.Equal("lab", finding.Domain);
		Assert.DoesNotContain(RetryRecords(catalog.History), static record => record.Action == FeatureAction.Updated);
		Assert.Equal(5, options.Get("lab").MaxAttempts);
		Assert.Equal(1, options.CurrentValue.MaxAttempts);
	}

	/// <summary>
	/// Verifies that an update after a host policy replaced the policy of the package is the same problem: the selection that is in force counts, not one that was made before it.
	/// </summary>
	[Fact]
	public void UpdateConnectRetry_AfterAHostPolicyReplacedThePackagePolicy_RecordsAProblem()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers(Domain).UseConnectRetryPolicy().UseConnectRetryPolicy<HostPolicy>().UpdateConnectRetry(static options => options.MaxAttempts = 3);
		ServiceProvider provider = Build(services);

		// Act
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();
		FeatureFinding problem = Assert.Single(catalog.Findings, static finding => finding.Severity == FeatureSeverity.Problem);

		// Assert
		Assert.Equal(NOT_SELECTED, problem.Text);
		Assert.DoesNotContain(RetryRecords(catalog.History), static record => record.Action == FeatureAction.Updated);
		_ = Assert.IsType<HostPolicy>(provider.GetRequiredService<IConnectRetryPolicy>());
	}

	/// <summary>
	/// Verifies that updates apply in call order after the callback of the selection, and that an invalid value fails the validation of the options at the first resolution of the policy, with a message that names the option.
	/// </summary>
	[Fact]
	public void UpdateConnectRetry_WithAnInvalidValue_FailsTheValidationOfTheOptions()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers(Domain)
			.UseConnectRetryPolicy(static options => options.MaxAttempts = 2)
			.UpdateConnectRetry(static options => options.MaxAttempts = 3)
			.UpdateConnectRetry(static options => options.MaxAttempts = 99);
		ServiceProvider provider = Build(services);

		// Act
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IConnectRetryPolicy>());

		// Assert
		Assert.Equal("MaxAttempts must be from 1 to 8.", Assert.Single(failure.Failures));
	}

	/// <summary>
	/// Verifies that an update before the selection is a problem of the feature log, because nothing selected the policy yet to read the options, even when the selection follows; the options still carry the update.
	/// </summary>
	[Fact]
	public void UpdateConnectRetry_BeforeTheSelection_RecordsAProblem_EvenWhenTheSelectionFollows()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers(Domain).UpdateConnectRetry(static options => options.MaxAttempts = 3).UseConnectRetryPolicy();
		ServiceProvider provider = Build(services);

		// Act
		FeatureFinding finding = Assert.Single(provider.GetRequiredService<FeatureCatalog>().Findings);
		IConnectRetryPolicy policy = provider.GetRequiredService<IConnectRetryPolicy>();

		// Assert
		Assert.Equal(FeatureSeverity.Problem, finding.Severity);
		Assert.Equal(NOT_SELECTED, finding.Text);
		Assert.Equal(PACKAGE, finding.Owner);
		_ = Assert.IsType<ConnectRetryPolicy>(policy);
		Assert.Equal(3, policy.MaxAttempts);
	}
}
