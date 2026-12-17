// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

public sealed partial class TransportConflictTests
{
	#region Not a problem

	/// <summary>
	/// Verifies that one owner that adds a name twice is one claim, which a package that adds its transport on every call needs: the history holds the one record and nothing is reported.
	/// </summary>
	[Fact]
	public void AddTransport_BySameOwnerTwice_IsNotAProblem()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = AddLink(AddLink(services.AddNetTillerWithoutDefaultRecords(), FIRST, LINK), FIRST, LINK);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Empty(TransportFindings(provider));
		_ = Assert.Single(CatalogOf(provider).History);
		_ = provider.GetRequiredService<IOptions<NetTillerOptions>>().Value;
	}

	/// <summary>
	/// Verifies that one owner that adds a name in two spellings is still one claim.
	/// </summary>
	[Fact]
	public void AddTransport_BySameOwnerInTwoSpellings_IsNotAProblem()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = AddLink(AddLink(services.AddNetTillerWithoutDefaultRecords(), FIRST, LINK), FIRST, "ACME-Link");
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Empty(TransportFindings(provider));
		FeatureRecord record = Assert.Single(CatalogOf(provider).History);
		Assert.Equal(LINK, record.Key);
	}

	/// <summary>
	/// Verifies that one owner that adds its name in several credential domains has no conflict with itself: each domain has its own claim.
	/// </summary>
	[Fact]
	public void AddTransport_BySameOwnerInSeveralDomains_IsNotAProblem()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = AddLink(services.AddNetTillerWithoutDefaultRecords(), FIRST, LINK);
		_ = AddLink(services.AddNetTillerWithoutDefaultRecords(serviceKey: "lab"), FIRST, LINK);
		_ = AddLink(services.AddNetTillerWithoutDefaultRecords(serviceKey: "prod"), FIRST, LINK);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Empty(TransportFindings(provider));
		Assert.Equal([null, "lab", "prod"], CatalogOf(provider).History.Select(static record => record.Domain));
	}

	/// <summary>
	/// Verifies that owners that add different names are not a conflict.
	/// </summary>
	[Fact]
	public void AddTransport_ByTwoOwnersWithDifferentNames_IsNotAProblem()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords();

		// Act
		_ = AddLink(AddLink(builder, FIRST, "a-link"), SECOND, "b-link");
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Empty(TransportFindings(provider));
		_ = provider.GetRequiredService<IOptions<NetTillerOptions>>().Value;
	}

	/// <summary>
	/// Verifies what the order of the host and an owner means: a host that selects the name with <c>UseCustomProtocol</c> after the owner added it takes the claim over and is not a problem, and its factory is
	/// registered; a host that selected the name first holds the first claim, so the owner that adds it later is the second one.
	/// </summary>
	/// <param name="hostFirst">Whether the host selects its factory before the owner adds the name.</param>
	/// <param name="problems">The number of problems that are expected.</param>
	[Theory]
	[InlineData(false, 0)]
	[InlineData(true, 1)]
	public void UseCustomProtocol_ByTheHostForANameOfAnOwner_IsAProblemOnlyWhenTheHostWasFirst(bool hostFirst, int problems)
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords();
		PackageFactory host = new(LINK);

		// Act
		if (hostFirst)
		{
			_ = builder.UseCustomProtocol(HOST, TransportDescriptor.ForCustom(LINK), host);
		}

		_ = AddLink(builder, FIRST, LINK);
		if (!hostFirst)
		{
			_ = builder.UseCustomProtocol(HOST, TransportDescriptor.ForCustom(LINK), host);
		}

		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal(problems, TransportFindings(provider).Count(static finding => finding.Severity == FeatureSeverity.Problem));
		Assert.Contains(host, provider.GetServices<IDeviceTransportFactory>());
		Assert.Equal(problems == 0, TryReadOptions(provider));
	}

	/// <summary>
	/// Verifies that the check reads the log only: two owners that register one factory without recording the name are not reported, which is what the contract suite of a package is for.
	/// </summary>
	[Fact]
	public void AddTransport_ByTwoOwnersThatRegisterAFactoryWithoutRecordingIt_IsNotReported()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithoutDefaultRecords();

		// Act
		services.AddSingleton<IDeviceTransportFactory>(new PackageFactory(LINK));
		services.AddSingleton<IDeviceTransportFactory>(new PackageFactory(LINK));
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Empty(TransportFindings(provider));
		_ = provider.GetRequiredService<IOptions<NetTillerOptions>>().Value;
	}

	/// <summary>
	/// Verifies that a callback that threw after an owner added a name keeps the record, because callbacks are not rolled back: an owner that adds the name afterwards is the second claim.
	/// </summary>
	[Fact]
	public void AddTransport_AfterACallbackThatThrew_ConflictsWithTheRecordItLeft()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords();

		// Act
		_ = Assert.Throws<InvalidOperationException>(() => builder.ConfigureDecorators(scope =>
		{
			_ = AddLink(builder, FIRST, LINK);
			throw new InvalidOperationException("The callback cannot be completed.");
		}));
		_ = AddLink(builder, SECOND, LINK);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		FeatureFinding problem = Assert.Single(TransportFindings(provider));
		Assert.Equal(SECOND, problem.Owner);
	}

	/// <summary>
	/// Verifies that a conflicting call writes no record of its own: the record of the first owner stays in force, and the history holds that record only.
	/// </summary>
	[Fact]
	public void AddTransport_ConflictingCall_KeepsTheFirstOwnersRecord_AndWritesNoRecordOfItsOwn()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = AddLink(AddLink(services.AddNetTillerWithoutDefaultRecords(), FIRST, LINK), SECOND, LINK);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		FeatureCatalog catalog = CatalogOf(provider);
		FeatureRecord record = Assert.Single(catalog.History);
		Assert.Equal(FIRST, record.Owner);
		Assert.Equal(record, Assert.Single(catalog.Effective));
	}

	/// <summary>
	/// Verifies that a name that is not valid is refused before anything is written: the log holds no record and no finding for it.
	/// </summary>
	[Fact]
	public void AddTransport_WithANameThatIsNotValid_IsRefusedAndWritesNothing()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords();

		// Act
		_ = Assert.Throws<ArgumentException>(() => _ = FeatureOperations.Add(builder, FIRST, FeatureSeams.SESSION_PROTOCOL, "not a name", FeatureScope.Domain));

		// Assert
		FeatureLog log = FeatureLog.For(services);
		Assert.Empty(log.History);
		Assert.Empty(log.Findings);
	}

	/// <summary>
	/// Verifies that a name that an owner selected, and that a second owner then adds, is the same problem: the name is taken whichever verb took it, and only the one finding is written.
	/// </summary>
	[Fact]
	public void AddTransport_ByAnotherOwnerOnASelectedName_ReportsTheNameOnly()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords();
		FeatureOperations.Select(builder, FIRST, FeatureSeams.SESSION_PROTOCOL, LINK, FeatureScope.Domain);

		// Act
		_ = AddLink(builder, SECOND, LINK);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		FeatureFinding problem = Assert.Single(TransportFindings(provider));
		Assert.Equal(new FeatureFinding(FeatureSeams.SESSION_PROTOCOL, LINK, null, FeatureSeverity.Problem, ADDED_TEXT, SECOND), problem);
		Assert.Equal(FIRST, Assert.Single(CatalogOf(provider).Effective).Owner);
	}

	#endregion
}
