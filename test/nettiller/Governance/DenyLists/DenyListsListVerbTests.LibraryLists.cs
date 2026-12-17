// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Hosting;

namespace GoldBull.NetTiller.Governance.DenyLists;

public sealed partial class DenyListsListVerbTests
{
	#region The lists of the library

	/// <summary>
	/// Verifies that adding the lists attaches the list of the library to each of the 14 platforms that has one, and to no other: the generic platform has none, and an alias answers with the list of its platform.
	/// </summary>
	[Fact]
	public void AddDangerousCommandLists_AttachesTheLibraryListToEachPlatformThatHasOne()
	{
		// Arrange
		ServiceCollection services = Services(static drivers => drivers.AddDangerousCommandLists());

		// Act
		DeviceDriverRegistry registry = RegistryOf(services);

		// Assert
		Assert.Equal(_listed, PlatformsWithAList(registry));
		Assert.Null(ListOf(registry, "generic"));
		Assert.Equal(ListOf(registry, "cisco_ios"), ListOf(registry, "cisco_xe"));
		Assert.Equal(ListOf(registry, "cisco_ios"), ListOf(registry, "cisco_ioswlc"));
		Assert.Equal(["reload", "write erase", "erase startup-config", "erase nvram:", "erase flash:", "format", "delete /force"], ListOf(registry, "cisco_ios")!.Commands);
		Assert.True(ListOf(registry, "juniper")!.Denies("request system zeroize"));
		Assert.Empty(registry.VerifyExtensions());
		Assert.Null(Record.Exception(() => OptionsOf(services)));
	}

	/// <summary>
	/// Verifies that adding the lists records one addition for each list, under the key of the extension of its platform, for the whole container, with the full name of the assembly of the package as owner, and that nothing is a finding.
	/// </summary>
	[Fact]
	public void AddDangerousCommandLists_RecordsOneAdditionForEachListWithoutAFinding()
	{
		// Arrange
		ServiceCollection services = Services(static drivers => drivers.AddDangerousCommandLists());

		// Act
		FeatureCatalog catalog = CatalogOf(services);
		FeatureRecord[] records = [.. catalog.History.Where(static record => record.Owner == PACKAGE)];

		// Assert
		Assert.Equal([.. _listed.Select(ListKey)], [.. records.Select(static record => record.Key).Order(StringComparer.Ordinal)]);
		Assert.All(records, static record =>
		{
			Assert.Equal(FeatureSeams.PLATFORM_DATA, record.Seam);
			Assert.Equal(FeatureAction.Added, record.Action);
			Assert.Equal(FeatureScope.Container, record.Scope);
			Assert.Equal(typeof(DenyListsOptions).Assembly.GetName().Name, record.Owner);
		});
		Assert.Empty(catalog.Findings);
	}

	/// <summary>
	/// Verifies that a second call changes nothing: no record, no finding, and one policy, one validator and one binding of the options however often the lists are added.
	/// </summary>
	[Fact]
	public void AddDangerousCommandLists_CalledTwice_ChangesNothingTheSecondTime()
	{
		// Arrange
		ServiceCollection once = Services(static drivers => drivers.AddDangerousCommandLists());
		ServiceCollection twice = Services(static drivers => drivers.AddDangerousCommandLists().AddDangerousCommandLists());

		// Act
		FeatureCatalog catalog = CatalogOf(twice);

		// Assert
		Assert.Equal(CatalogOf(once).History.Count, catalog.History.Count);
		Assert.Empty(catalog.Findings);
		Assert.Equal(once.Count, twice.Count);
		Assert.Equal(1, twice.Count(static descriptor => descriptor.ServiceType == typeof(ICommandPolicy)));
		Assert.Equal(1, twice.Count(static descriptor => descriptor.ServiceType == typeof(IConfigureOptions<DenyListsOptions>)));
	}

	/// <summary>
	/// Verifies that a call from a keyed builder is information that the lists apply to every credential domain, once for each list, and never a problem, and that the lists are attached all the same.
	/// </summary>
	[Fact]
	public void AddDangerousCommandLists_FromAKeyedBuilder_SaysItAppliesToEveryDomainForEachList()
	{
		// Arrange
		ServiceCollection services = Services(static drivers => drivers.AddDangerousCommandLists(), domain: "lab");

		// Act
		FeatureCatalog catalog = CatalogOf(services);

		// Assert
		FeatureFinding[] own = [.. catalog.Findings.Where(static finding => finding.Owner == PACKAGE)];
		Assert.Equal([.. _listed.Select(ListKey)], [.. own.Select(static finding => finding.Key).Order(StringComparer.Ordinal)]);
		Assert.All(own, static finding =>
		{
			Assert.Equal(FeatureSeverity.Information, finding.Severity);
			Assert.Equal(PACKAGE, finding.Owner);
			Assert.Contains("applies to every credential domain", finding.Text, StringComparison.Ordinal);
		});
		Assert.Equal(_listed, PlatformsWithAList(RegistryOf(services)));
	}

	#endregion

	#region Call order

	/// <summary>
	/// Verifies that a list added for a device type before the driver of the device type is added is attached to the driver, with no problem, whether the call names the platform or one of its aliases.
	/// </summary>
	/// <param name="deviceType">The device type of the call.</param>
	[Theory]
	[InlineData("acme_os")]
	[InlineData("acme_old")]
	public void AddDangerousCommandLists_BeforeTheDriverIsAdded_AttachesToTheDriver(string deviceType)
	{
		// Arrange
		ServiceCollection services = Services(drivers =>
		{
			_ = drivers.AddDangerousCommandLists(deviceType, _custom);
			Acme(drivers);
		});

		// Act
		DeviceDriverRegistry registry = RegistryOf(services);

		// Assert
		Assert.Equal(_custom, ListOf(registry, "acme_os"));
		Assert.Equal(_custom, ListOf(registry, "acme_old"));
		Assert.Empty(registry.VerifyExtensions());
		Assert.Empty(CatalogOf(services).Findings);
	}

	/// <summary>
	/// Verifies that a list added for a device type after the driver of the device type is added is attached to the driver.
	/// </summary>
	[Fact]
	public void AddDangerousCommandLists_AfterTheDriverIsAdded_AttachesToTheDriver()
	{
		// Arrange
		ServiceCollection services = Services(static drivers =>
		{
			Acme(drivers);
			_ = drivers.AddDangerousCommandLists("acme_os", _custom);
		});

		// Act
		DeviceDriverRegistry registry = RegistryOf(services);

		// Assert
		Assert.Equal(_custom, ListOf(registry, "acme_os"));
		Assert.Empty(registry.VerifyExtensions());
	}

	/// <summary>
	/// Verifies that a second call that adds a list for a device type attaches it, after the call that adds the lists of the library has been made, and before it too: the first call does not stand in for the next one.
	/// </summary>
	/// <param name="libraryFirst">Whether the call that adds the lists of the library comes first.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void AddDangerousCommandLists_WithNewEntriesInASecondCall_AttachesThem(bool libraryFirst)
	{
		// Arrange
		ServiceCollection both = Services(drivers =>
		{
			Acme(drivers);
			if (libraryFirst)
			{
				_ = drivers.AddDangerousCommandLists().AddDangerousCommandLists("acme_os", _custom);
			}
			else
			{
				_ = drivers.AddDangerousCommandLists("acme_os", _custom).AddDangerousCommandLists();
			}
		});

		// Act
		DeviceDriverRegistry registry = RegistryOf(both);

		// Assert
		Assert.Equal([.. _listed.Append("acme_os").Order(StringComparer.Ordinal)], PlatformsWithAList(registry));
		Assert.Equal(_custom, ListOf(registry, "acme_os"));
		Assert.Equal(1, both.Count(static descriptor => descriptor.ServiceType == typeof(ICommandPolicy)));
		Assert.Empty(registry.VerifyExtensions());
	}

	/// <summary>
	/// Verifies that a host that holds the drivers of Linux only can add the lists of the library, which hold lists for the other vendors, without a start-up problem, whichever comes first, the removal of the other drivers or the call that adds the lists: the
	/// lists of the platforms that are not there are skipped (or go with their driver, as information), and the list of Linux is attached.
	/// </summary>
	/// <param name="listsFirst">Whether the call that adds the lists comes before the removal of the other drivers.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task AddDangerousCommandLists_ForAHostWithLinuxOnly_IsNoStartUpProblemWhateverTheOrder(bool listsFirst)
	{
		// Arrange
		using IHost host = Host.CreateDefaultBuilder()
			.ConfigureServices((_, services) => services.AddNetTiller("NetTiller", validateOptionsOnStart: true).ConfigureDrivers(drivers => KeepLinuxOnly(drivers, listsFirst)))
			.Build();

		// Act
		await host.StartAsync(Ct);
		DeviceDriverRegistry registry = host.Services.GetRequiredService<DeviceDriverRegistry>();
		FeatureCatalog catalog = host.Services.GetRequiredService<FeatureCatalog>();
		await host.StopAsync(Ct);

		// Assert
		Assert.Equal(["linux"], PlatformsWithAList(registry));
		Assert.Empty(registry.VerifyExtensions());
		Assert.Empty(catalog.OpenProblems);
		Assert.False(registry.IsSupported("cisco_ios"));
		Assert.All(catalog.Findings, static finding => Assert.Equal(FeatureSeverity.Information, finding.Severity));
	}

	#endregion
}
