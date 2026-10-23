// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// Tests of the opener that gives the verb of a driver package the configuration-rules scope from the drivers scope (<see cref="DriversBuilderExtensions.ConfigureConfigRules"/>): when the callback runs, which scope it gets, what the opener returns, and
/// what it records.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DriversBuilderConfigRulesTests
{
	private const string LAB = "lab";

	private static readonly FamilyVolatileLineRule _rule = new(ConfigFamilyId.FromName("probe_os"), @"^probe-stamp \d+$", "A stamp that changes on every read.");

	/// <summary>
	/// Verifies that the callback runs before the opener returns, with a scope over the service collection of the drivers scope, and that the opener returns the drivers scope it was called on.
	/// </summary>
	[Fact]
	public void ConfigureConfigRules_OnTheDefaultDriversScope_RunsTheCallbackAtOnceOverTheSameCollection()
	{
		// Arrange
		ServiceCollection services = new();
		bool ran = false;
		IServiceCollection? scopeServices = null;
		IDriversBuilder? returned = null;
		IDriversBuilder? opened = null;

		// Act
		_ = services.AddNetTiller().ConfigureDrivers(drivers =>
		{
			opened = drivers;
			returned = drivers.ConfigureConfigRules(rules =>
			{
				ran = true;
				scopeServices = rules.Services;
			});
		});

		// Assert
		Assert.True(ran);
		Assert.Same(services, scopeServices);
		Assert.Same(opened, returned);
	}

	/// <summary>
	/// Verifies that the scope is the one of the default domain whichever builder the drivers scope came from: a keyed drivers scope gets a scope without a service key, and a rule that the callback adds through it writes no information that it applies to
	/// every domain (the drivers verbs write that already, and the rules belong to the whole container).
	/// </summary>
	[Fact]
	public void ConfigureConfigRules_OnAKeyedDriversScope_OpensTheScopeOfTheDefaultDomain()
	{
		// Arrange
		ServiceCollection services = new();
		string? scopeName = LAB;
		bool ran = false;

		// Act
		_ = services.AddNetTiller(configure: null, serviceKey: LAB).ConfigureDrivers(drivers => drivers.ConfigureConfigRules(rules =>
		{
			ran = true;
			scopeName = rules.Name;
			_ = rules.AddFamilyVolatileLineRule(_rule);
		}));
		using ServiceProvider provider = services.BuildServiceProvider();
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();

		// Assert
		Assert.True(ran);
		Assert.Null(scopeName);
		Assert.Empty(catalog.Findings);
		Assert.Single(catalog.Effective, static record => record.Key == ConfigBuilderExtensions.FamilyVolatileRuleKey(_rule) && record.Domain is null);
	}

	/// <summary>
	/// Verifies that the opener checks its arguments before it does anything and names the argument that is null.
	/// </summary>
	[Fact]
	public void ConfigureConfigRules_WithANullArgument_ThrowsAndNamesTheArgument()
	{
		// Arrange
		ServiceCollection services = new();
		bool called = false;

		// Act
		ArgumentNullException noDrivers = Assert.Throws<ArgumentNullException>(static () => DriversBuilderExtensions.ConfigureConfigRules(null!, static _ => { }));
		_ = services.AddNetTiller().ConfigureDrivers(drivers => called = Assert.Throws<ArgumentNullException>(() => drivers.ConfigureConfigRules(null!)).ParamName == "configure");

		// Assert
		Assert.Equal("drivers", noDrivers.ParamName);
		Assert.True(called);
	}

	/// <summary>
	/// Verifies that an exception of the callback reaches the caller unchanged, and that what the callback did before it threw stays done.
	/// </summary>
	[Fact]
	public void ConfigureConfigRules_WhenTheCallbackThrows_RaisesTheSameExceptionAndKeepsWhatWasDone()
	{
		// Arrange
		ServiceCollection services = new();
		InvalidOperationException failure = new("stop");
		Exception? caught = null;

		// Act
		_ = services.AddNetTiller().ConfigureDrivers(drivers => caught = Record.Exception(() => drivers.ConfigureConfigRules(rules =>
		{
			_ = rules.AddFamilyVolatileLineRule(_rule);
			throw failure;
		})));
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Same(failure, caught);
		Assert.Single(provider.GetRequiredService<FeatureCatalog>().Effective, static record => record.Key == ConfigBuilderExtensions.FamilyVolatileRuleKey(_rule));
	}
}
