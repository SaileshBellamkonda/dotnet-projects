// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.NetTiller.Management.Archive.PostgreSQL;

/// <summary>
/// What <c>UsePostgreSqlArchive</c> registers. No test opens a connection: a data source opens nothing until it is used.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit discovers only public test classes.")]
public sealed class PostgreSqlConfigArchiveBuilderExtensionsTests
{
	private static NpgsqlDataSource UnusedDataSource() => NpgsqlDataSource.Create("Host=127.0.0.1;Port=1;Username=archive;Database=archive");

	private static ServiceCollection NewServices()
	{
		ServiceCollection services = new();
		_ = services.AddSingleton(static _ => UnusedDataSource());
		return services;
	}

	[Fact]
	public void UsePostgreSqlArchive_RegistersTheStoreWithItsOptions()
	{
		ServiceCollection services = NewServices();
		INetTillerBuilder builder = services.AddNetTiller();

		INetTillerBuilder returned = builder.UsePostgreSqlArchive(configure: static options => options.MaxTextChars = 77, maxVersionsPerDevice: 3);
		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Same(builder, returned);
		PostgreSqlConfigArchiveStore store = Assert.IsType<PostgreSqlConfigArchiveStore>(provider.GetRequiredService<IConfigArchiveStore>());
		Assert.Equal(77, store.MaxTextChars);
		Assert.Equal(3, store.MaxVersionsPerDevice);
		Assert.Same(provider.GetRequiredService<NpgsqlDataSource>(), store.DataSource);
	}

	[Fact]
	public void UsePostgreSqlArchive_ByDefault_KeepsEveryVersion()
	{
		ServiceCollection services = NewServices();
		_ = services.AddNetTiller().UsePostgreSqlArchive("  ");
		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Equal(0, Assert.IsType<PostgreSqlConfigArchiveStore>(provider.GetRequiredService<IConfigArchiveStore>()).MaxVersionsPerDevice);
	}

	[Fact]
	public void UsePostgreSqlArchive_WithAKey_ReadsTheDataSourceOfThatKey()
	{
		ServiceCollection services = NewServices();
		_ = services.AddKeyedSingleton("archive", static (_, _) => UnusedDataSource());
		_ = services.AddNetTiller().UsePostgreSqlArchive("archive");
		using ServiceProvider provider = services.BuildServiceProvider();

		PostgreSqlConfigArchiveStore store = Assert.IsType<PostgreSqlConfigArchiveStore>(provider.GetRequiredService<IConfigArchiveStore>());

		Assert.Same(provider.GetRequiredKeyedService<NpgsqlDataSource>("archive"), store.DataSource);
	}

	[Fact]
	public void UsePostgreSqlArchive_AndAnotherSelection_ReplaceEachOther()
	{
		using NpgsqlDataSource dataSource = UnusedDataSource();
		PostgreSqlConfigArchiveStore instance = new(dataSource, new ConfigArchiveOptions());
		ServiceCollection services = NewServices();
		INetTillerBuilder builder = services.AddNetTiller().UseArchive(instance);

		_ = builder.UsePostgreSqlArchive();
		ServiceDescriptor own = Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(IConfigArchiveStore));
		_ = builder.UseArchive(instance);
		ServiceDescriptor last = Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(IConfigArchiveStore));

		Assert.NotSame(own, last);
		using ServiceProvider provider = services.BuildServiceProvider();
		Assert.Same(instance, provider.GetRequiredService<IConfigArchiveStore>());
	}

	[Fact]
	public void UsePostgreSqlArchive_WithABadArgument_Throws()
	{
		using NpgsqlDataSource dataSource = UnusedDataSource();
		INetTillerBuilder builder = NewServices().AddNetTiller();

		Assert.Equal("builder", Assert.Throws<ArgumentNullException>(static () => PostgreSqlConfigArchiveBuilderExtensions.UsePostgreSqlArchive(null!)).ParamName);
		_ = Assert.Throws<ArgumentOutOfRangeException>(() => builder.UsePostgreSqlArchive(maxVersionsPerDevice: -1));
		_ = Assert.Throws<ArgumentOutOfRangeException>(() => new PostgreSqlConfigArchiveStore(dataSource, new ConfigArchiveOptions()) { MaxVersionsPerDevice = -1 });
	}
}
