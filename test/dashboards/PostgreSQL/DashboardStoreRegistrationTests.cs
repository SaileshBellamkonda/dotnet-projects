// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Dashboards.PostgreSQL;

/// <summary>What the registration refuses before anything is connected.</summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit needs a public type.")]
public sealed class DashboardStoreRegistrationTests
{
	[Theory]
	[InlineData("", 3)]
	[InlineData("  ", 3)]
	[InlineData("tenant", 0)]
	[InlineData("tenant", 1001)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void SettingsOutOfRange_AreRefused(string tenant, int keptRevisions)
		=> Assert.ThrowsAny<ArgumentException>(() => new ServiceCollection().AddPostgreSqlDashboardStore(options =>
		{
			options.Tenant = tenant;
			options.KeptRevisions = keptRevisions;
		}));

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ASecondRegistrationWithOtherSettings_IsRefused()
	{
		IServiceCollection services = new ServiceCollection().AddPostgreSqlDashboardStore(static options => options.Tenant = "one");
		_ = services.AddPostgreSqlDashboardStore(static options => options.Tenant = "one");

		_ = Assert.Throws<InvalidOperationException>(() => services.AddPostgreSqlDashboardStore(static options => options.Tenant = "two"));
		_ = Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(IDashboardStore));
	}
}
