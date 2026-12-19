// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Options;

namespace GoldBull.OpsRotaPlus.Store;

/// <summary>The active-list row cap as a host sets it: no database is needed, because nothing connects.</summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RowCapOptionsTests
{
	[Fact]
	public void TheCap_IsOneHundredThousand_UnlessTheHostSetsOne()
	{
		using ServiceProvider provider = Services().AddOpsRotaPlusPostgreSQL().BuildServiceProvider();

		Assert.Equal(100_000, Cap(provider.GetRequiredService<IOpsRotaPlusDataOperations>()));
	}

	[Fact]
	public void TheCap_OfTheHost_ReachesTheStore()
	{
		using ServiceProvider provider = Services().AddOpsRotaPlusPostgreSQL(configure: static options => options.MaxActiveRows = 3).BuildServiceProvider();

		Assert.Equal(3, Cap(provider.GetRequiredService<IOpsRotaPlusDataOperations>()));
	}

	[Fact]
	public void AKeyedRegistration_KeepsItsOwnCap()
	{
		ServiceCollection services = Services();
		services.AddKeyedSingleton("other", (_, _) => NpgsqlDataSource.Create("Host=localhost"));
		services.AddOpsRotaPlusPostgreSQL();
		services.AddOpsRotaPlusPostgreSQL("tenant", configure: static options => options.MaxActiveRows = 3);
		services.AddOpsRotaPlusPostgreSQL("elsewhere", "other", static options => options.MaxActiveRows = 4);
		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Equal(100_000, Cap(provider.GetRequiredService<IOpsRotaPlusDataOperations>()));
		Assert.Equal(3, Cap(provider.GetRequiredKeyedService<IOpsRotaPlusDataOperations>("tenant")));
		Assert.Equal(4, Cap(provider.GetRequiredKeyedService<IOpsRotaPlusDataOperations>("elsewhere")));
	}

	[Theory]
	[InlineData(0)]
	[InlineData(-1)]
	public void ACapBelowOne_FailsTheStartOfTheHost(int cap)
	{
		using ServiceProvider provider = Services().AddOpsRotaPlusPostgreSQL(configure: options => options.MaxActiveRows = cap).BuildServiceProvider();

		OptionsValidationException refused = Assert.Throws<OptionsValidationException>(provider.GetRequiredService<IStartupValidator>().Validate);

		Assert.Contains("OpsRotaPlusPostgreSqlOptions.MaxActiveRows must be at least 1.", refused.Message, StringComparison.Ordinal);
	}

	private static ServiceCollection Services()
	{
		ServiceCollection services = new();
		services.AddSingleton(static _ => NpgsqlDataSource.Create("Host=localhost"));

		return services;
	}

	private static int Cap(IOpsRotaPlusDataOperations operations) => Assert.IsType<OpsRotaPlusDataOperations>(operations).MaxActiveRows;
}
