// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// Tests of the attach-if-present option of <see cref="DriverOperations.AddExtension(IDriversBuilder, string, string, IPlatformExtension, bool)"/>: an extension that a package supplies for platforms it cannot know to be there is held until the
/// registry is built and attached only to a platform that a driver of the model answers to, without a problem for the rest, whatever order the calls were made in; and what stays as it was: an extension that a host attaches is still a problem
/// when no driver takes it, and the removal of a driver still takes the extension out and says whose it was.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DriverAttachIfPresentTests
{
	private const string OWNER = DriverScopes.OWNER;

	private const string OTHER = DriverScopes.OTHER_OWNER;

	private const string KEY = "acme.first";

	private const string EXTENSION_WENT = "The platform extension was attached to a driver that was removed, so it was removed with it.";

	private const string ORPHAN = "The extension 'acme.first' is attached to the platform 'acme_os', which no driver of the registry is registered under.";

	private static void AttachIfPresent(IDriversBuilder drivers, string platform, string value = "") => DriverOperations.AddExtension(drivers, OTHER, platform, new StubExtension(KEY, value), attachIfPresent: true);

	private static NetTillerOptions OptionsOf(ServiceCollection services)
	{
		using ServiceProvider provider = services.BuildServiceProvider();
		return provider.GetRequiredService<IOptions<NetTillerOptions>>().Value;
	}

	#region A platform that no driver answers to

	/// <summary>
	/// Verifies that an extension attached if present to a platform that no driver is registered under is no problem: the registry reports nothing, the options validate, the platform stays unsupported, and the attachment is recorded for the package.
	/// </summary>
	[Fact]
	public void AddExtension_IfPresent_ToAPlatformNoDriverIsRegisteredUnder_IsNoProblemAndNothingIsAttached()
	{
		// Arrange
		ServiceCollection services = DriverScopes.Configure(static drivers => AttachIfPresent(drivers, "acme_os"));

		// Act
		DeviceDriverRegistry registry = DriverScopes.RegistryOf(services);
		Exception? invalid = Record.Exception(() => OptionsOf(services));
		FeatureCatalog catalog = DriverScopes.CatalogOf(services);

		// Assert
		Assert.Empty(registry.VerifyExtensions());
		Assert.Null(invalid);
		Assert.False(registry.IsSupported("acme_os"));
		Assert.Empty(catalog.Findings);
		Assert.Equal(new FeatureRecord(FeatureSeams.PLATFORM_DATA, "extension.acme_os.acme.first", FeatureAction.Added, FeatureScope.Container, null, OTHER), Assert.Single(catalog.History));
	}

	/// <summary>
	/// Verifies that the extension that a host attaches without the option is still a problem for a platform that no driver is registered under, whether the option is left out or given as false, and that the problem is the only one when an entry attached if
	/// present sits beside it.
	/// </summary>
	/// <param name="explicitOption">Whether the call gives the option as false instead of leaving it out.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void AddExtension_WithoutTheOption_ToAPlatformNoDriverIsRegisteredUnder_IsStillAnOrphanProblem(bool explicitOption)
	{
		// Arrange
		ServiceCollection services = DriverScopes.Configure(drivers =>
		{
			if (explicitOption)
			{
				DriverOperations.AddExtension(drivers, OTHER, "acme_os", new StubExtension(KEY), attachIfPresent: false);
			}
			else
			{
				DriverOperations.AddExtension(drivers, OTHER, "acme_os", new StubExtension(KEY));
			}

			AttachIfPresent(drivers, "beta_os");
		});

		// Act
		IReadOnlyList<string> problems = DriverScopes.RegistryOf(services).VerifyExtensions();
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => OptionsOf(services));

		// Assert
		Assert.Equal([ORPHAN], problems);
		Assert.Equal(ORPHAN, Assert.Single(failure.Failures));
	}

	/// <summary>
	/// Verifies that an entry attached if present is not an orphan after another entry for a platform that a driver does answer to was attached, and that only the entry for the absent platform is left out.
	/// </summary>
	[Fact]
	public void AddExtension_IfPresent_ForAPresentAndAnAbsentPlatform_AttachesToThePresentOneOnly()
	{
		// Arrange
		ServiceCollection services = DriverScopes.Configure(static drivers =>
		{
			AttachIfPresent(drivers, "acme_os", "absent");
			AttachIfPresent(drivers, "generic", "present");
		});

		// Act
		DeviceDriverRegistry registry = DriverScopes.RegistryOf(services);

		// Assert
		Assert.Equal("present", Assert.IsType<StubExtension>(DriverScopes.Read(registry, "generic").Extensions[KEY]).Value);
		Assert.False(registry.TryGetPlatform("acme_os", out _));
		Assert.Empty(registry.VerifyExtensions());
	}

	#endregion

	#region Call order

	/// <summary>
	/// Verifies that an extension attached if present before the driver of its platform is added attaches to that driver, and so does the extension of an alias of the platform, and that nothing is reported.
	/// </summary>
	[Fact]
	public void AddExtension_IfPresent_BeforeTheDriverIsAdded_AttachesToTheDriverWhenTheRegistryIsBuilt()
	{
		// Arrange
		ServiceCollection services = DriverScopes.Configure(static drivers =>
		{
			AttachIfPresent(drivers, "acme_os", "by name");
			DriverOperations.AddExtension(drivers, OTHER, "acme_old", new StubExtension("acme.second", "by alias"), attachIfPresent: true);
			_ = drivers.Add(OWNER, DriverScopes.Definition("acme_os", "Acme", "acme_old"));
		});

		// Act
		DeviceDriverRegistry registry = DriverScopes.RegistryOf(services);

		// Assert
		PlatformDescriptor platform = DriverScopes.Read(registry, "acme_old");
		Assert.Equal("by name", Assert.IsType<StubExtension>(platform.Extensions[KEY]).Value);
		Assert.Equal("by alias", Assert.IsType<StubExtension>(platform.Extensions["acme.second"]).Value);
		Assert.Empty(registry.VerifyExtensions());
		Assert.Empty(DriverScopes.CatalogOf(services).Findings);
	}

	/// <summary>
	/// Verifies that an extension attached if present after the driver of its platform was added attaches to it, whether the call names the platform or one of its aliases.
	/// </summary>
	[Fact]
	public void AddExtension_IfPresent_AfterTheDriverIsAdded_AttachesToTheDriver()
	{
		// Arrange
		ServiceCollection services = DriverScopes.Configure(static drivers =>
		{
			_ = drivers.Add(OWNER, DriverScopes.Definition("acme_os", "Acme", "acme_old"));
			AttachIfPresent(drivers, "acme_old", "by alias");
		});

		// Act
		DeviceDriverRegistry registry = DriverScopes.RegistryOf(services);

		// Assert
		Assert.Equal("by alias", Assert.IsType<StubExtension>(DriverScopes.Read(registry, "acme_os").Extensions[KEY]).Value);
		Assert.Empty(registry.VerifyExtensions());
	}

	/// <summary>
	/// Verifies that an extension attached if present to a platform of the built-in drivers attaches to the platform and to every alias of it.
	/// </summary>
	[Fact]
	public void AddExtension_IfPresent_ToABuiltInPlatform_AttachesToItsNameAndItsAliases()
	{
		// Arrange
		ServiceCollection services = DriverScopes.Configure(static drivers => AttachIfPresent(drivers, "terminal_server"));

		// Act
		DeviceDriverRegistry registry = DriverScopes.RegistryOf(services);

		// Assert
		foreach (string key in (string[])["generic", "generic_termserver", "terminal_server"])
		{
			Assert.True(DriverScopes.Read(registry, key).Extensions.ContainsKey(KEY), key);
		}

		Assert.Empty(registry.VerifyExtensions());
	}

	/// <summary>
	/// Verifies that an extension that was attached if present to a platform whose driver was removed and added again is gone with the removal: the cascade of a removal stays what it is for every extension, so adding the driver again does not bring it back.
	/// </summary>
	[Fact]
	public void AddExtension_IfPresent_ThenTheDriverIsRemovedAndAddedAgain_IsNotBroughtBack()
	{
		// Arrange
		ServiceCollection services = DriverScopes.Configure(static drivers =>
		{
			_ = drivers.Add(OWNER, DriverScopes.Definition("acme_os"));
			AttachIfPresent(drivers, "acme_os");
			_ = drivers.Remove(OWNER, "acme_os");
			_ = drivers.Add(OWNER, DriverScopes.Definition("acme_os"));
		});

		// Act
		DeviceDriverRegistry registry = DriverScopes.RegistryOf(services);

		// Assert
		Assert.Empty(DriverScopes.Read(registry, "acme_os").Extensions);
		Assert.Empty(registry.VerifyExtensions());
	}

	#endregion

	#region Removal of a driver

	/// <summary>
	/// Verifies that removing a driver takes out an extension that another package attached if present, reports it as information under the owner of the extension with the fixed text, records the removal, and leaves the options valid.
	/// </summary>
	[Fact]
	public void Remove_ADriver_WithAnExtensionAttachedIfPresent_RemovesItAndReportsInformationNamingTheOwner()
	{
		// Arrange
		ServiceCollection services = DriverScopes.Configure(static drivers =>
		{
			_ = drivers.Add(OWNER, DriverScopes.Definition("acme_os"));
			AttachIfPresent(drivers, "acme_os");
			_ = drivers.Remove(OWNER, "acme_os");
		});

		// Act
		DeviceDriverRegistry registry = DriverScopes.RegistryOf(services);
		FeatureCatalog catalog = DriverScopes.CatalogOf(services);
		Exception? invalid = Record.Exception(() => OptionsOf(services));

		// Assert
		Assert.False(registry.IsSupported("acme_os"));
		Assert.Equal(new FeatureFinding(FeatureSeams.PLATFORM_DATA, "extension.acme_os.acme.first", null, FeatureSeverity.Information, EXTENSION_WENT, OTHER), Assert.Single(catalog.Findings));
		Assert.Contains(new FeatureRecord(FeatureSeams.PLATFORM_DATA, "extension.acme_os.acme.first", FeatureAction.Removed, FeatureScope.Container, null, OWNER), catalog.History);
		Assert.Null(invalid);
	}

	#endregion

	#region Update, Remove and the equal value

	/// <summary>
	/// Verifies that updating an extension that was attached if present replaces its value and keeps the option, so the entry is still no orphan for a platform that no driver answers to.
	/// </summary>
	[Fact]
	public void UpdateExtension_OfAnEntryAttachedIfPresent_ReplacesTheValueAndKeepsTheOption()
	{
		// Arrange
		ServiceCollection services = DriverScopes.Configure(static drivers =>
		{
			AttachIfPresent(drivers, "acme_os", "one");
			DriverOperations.UpdateExtension(drivers, OTHER, "acme_os", new StubExtension(KEY, "two"));
		});

		// Act
		DriverModel.ExtensionEntry entry = Assert.Single(DriverModel.Find(services)!.Extensions);
		DeviceDriverRegistry registry = DriverScopes.RegistryOf(services);

		// Assert
		Assert.Equal(new DriverModel.ExtensionEntry("acme_os", KEY, new StubExtension(KEY, "two"), OTHER) { IfPresent = true }, entry);
		Assert.Empty(registry.VerifyExtensions());
		Assert.Empty(DriverScopes.CatalogOf(services).Findings);
	}

	/// <summary>
	/// Verifies that an extension that a host updated, which was not attached if present, does not gain the option.
	/// </summary>
	[Fact]
	public void UpdateExtension_OfAnEntryAttachedWithoutTheOption_StaysAnOrphanProblem()
	{
		// Arrange
		ServiceCollection services = DriverScopes.Configure(static drivers =>
		{
			DriverOperations.AddExtension(drivers, OTHER, "acme_os", new StubExtension(KEY, "one"));
			DriverOperations.UpdateExtension(drivers, OTHER, "acme_os", new StubExtension(KEY, "two"));
		});

		// Act
		IReadOnlyList<string> problems = DriverScopes.RegistryOf(services).VerifyExtensions();

		// Assert
		Assert.Equal([ORPHAN], problems);
		Assert.False(Assert.Single(DriverModel.Find(services)!.Extensions).IfPresent);
	}

	/// <summary>
	/// Verifies that removing an extension that is held for a platform no driver answers to removes it and records the removal, and that a driver added afterwards finds nothing.
	/// </summary>
	[Fact]
	public void RemoveExtension_OfAnEntryHeldForAnAbsentPlatform_RemovesItAndRecordsTheRemoval()
	{
		// Arrange
		ServiceCollection services = DriverScopes.Configure(static drivers =>
		{
			AttachIfPresent(drivers, "acme_os");
			DriverOperations.RemoveExtension(drivers, OWNER, "acme_os", KEY);
			_ = drivers.Add(OWNER, DriverScopes.Definition("acme_os"));
		});

		// Act
		DeviceDriverRegistry registry = DriverScopes.RegistryOf(services);
		FeatureCatalog catalog = DriverScopes.CatalogOf(services);

		// Assert
		Assert.Empty(DriverModel.Find(services)!.Extensions);
		Assert.Empty(DriverScopes.Read(registry, "acme_os").Extensions);
		Assert.Empty(catalog.Findings);
		Assert.Equal([FeatureAction.Added, FeatureAction.Removed], catalog.History.Where(static record => record.Key == "extension.acme_os.acme.first").Select(static record => record.Action));
	}

	/// <summary>
	/// Verifies that the same value attached if present by a second package changes nothing, and that a different value is a problem for that package, as for any extension.
	/// </summary>
	[Fact]
	public void AddExtension_IfPresent_AgainFromAnotherPackage_FollowsTheRulesOfAnyExtension()
	{
		// Arrange
		ServiceCollection services = DriverScopes.Configure(static drivers =>
		{
			AttachIfPresent(drivers, "acme_os", "one");
			DriverOperations.AddExtension(drivers, OWNER, "acme_os", new StubExtension(KEY, "one"), attachIfPresent: true);
			DriverOperations.AddExtension(drivers, OWNER, "acme_os", new StubExtension(KEY, "two"), attachIfPresent: true);
		});

		// Act
		FeatureCatalog catalog = DriverScopes.CatalogOf(services);

		// Assert
		Assert.Equal("one", Assert.IsType<StubExtension>(Assert.Single(DriverModel.Find(services)!.Extensions).Extension).Value);
		FeatureFinding problem = Assert.Single(catalog.Findings);
		Assert.Equal(FeatureSeverity.Problem, problem.Severity);
		Assert.Equal(OWNER, problem.Owner);
		Assert.Single(catalog.History);
	}

	/// <summary>
	/// Verifies that an equal value attached without the option after it was attached if present makes the entry strict, and that an equal value attached if present after a strict one leaves it strict, so a host that insists on a platform is never
	/// quietened by a package that does not.
	/// </summary>
	/// <param name="strictFirst">Whether the call without the option comes first.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void AddExtension_OfAnEqualValueWithAndWithoutTheOption_LeavesTheEntryStrict(bool strictFirst)
	{
		// Arrange
		ServiceCollection services = DriverScopes.Configure(drivers =>
		{
			if (strictFirst)
			{
				DriverOperations.AddExtension(drivers, OWNER, "acme_os", new StubExtension(KEY, "one"));
				AttachIfPresent(drivers, "acme_os", "one");
			}
			else
			{
				AttachIfPresent(drivers, "acme_os", "one");
				DriverOperations.AddExtension(drivers, OWNER, "acme_os", new StubExtension(KEY, "one"));
			}
		});

		// Act
		IReadOnlyList<string> problems = DriverScopes.RegistryOf(services).VerifyExtensions();

		// Assert
		Assert.Equal([ORPHAN], problems);
		Assert.False(Assert.Single(DriverModel.Find(services)!.Extensions).IfPresent);
	}

	#endregion

	#region An alias that was added by name

	/// <summary>
	/// Verifies that an extension attached if present under an alias that was added by name (not an alias of the description of a platform) reaches the driver of the alias, whichever of the alias and the extension comes first, and so
	/// does the platform and every other alias of it: a call under such an alias is neither dropped nor reported.
	/// </summary>
	/// <param name="aliasFirst">Whether the call that adds the alias comes before the call that attaches the extension.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void AddExtension_IfPresent_UnderAnAliasAddedByName_AttachesToTheDriverOfTheAlias(bool aliasFirst)
	{
		// Arrange
		ServiceCollection services = DriverScopes.Configure(drivers =>
		{
			if (aliasFirst)
			{
				_ = drivers.AddAlias("lab_generic", "generic");
				AttachIfPresent(drivers, "lab_generic", "by alias");
			}
			else
			{
				AttachIfPresent(drivers, "lab_generic", "by alias");
				_ = drivers.AddAlias("lab_generic", "generic");
			}
		});

		// Act
		DeviceDriverRegistry registry = DriverScopes.RegistryOf(services);

		// Assert
		foreach (string key in (string[])["generic", "lab_generic", "generic_termserver", "terminal_server"])
		{
			Assert.Equal("by alias", Assert.IsType<StubExtension>(DriverScopes.Read(registry, key).Extensions[KEY]).Value);
		}

		Assert.Empty(registry.VerifyExtensions());
		Assert.Empty(DriverScopes.CatalogOf(services).Findings);
	}

	/// <summary>
	/// Verifies that an extension attached if present under an alias that was added by name, whose driver was removed (the alias goes with it), is left out without a problem, as an entry for a platform that has no driver is.
	/// </summary>
	[Fact]
	public void AddExtension_IfPresent_UnderAnAliasWhoseDriverWasRemoved_IsLeftOutWithoutAProblem()
	{
		// Arrange
		ServiceCollection services = DriverScopes.Configure(static drivers =>
		{
			_ = drivers.Add(OWNER, DriverScopes.Definition("acme_os"));
			_ = drivers.AddAlias("lab_acme", "acme_os");
			AttachIfPresent(drivers, "lab_acme", "by alias");
			_ = drivers.Remove(OWNER, "acme_os");
		});

		// Act
		DeviceDriverRegistry registry = DriverScopes.RegistryOf(services);

		// Assert
		Assert.False(registry.IsSupported("acme_os"));
		Assert.False(registry.IsSupported("lab_acme"));
		Assert.Empty(registry.VerifyExtensions());
		Assert.Null(Record.Exception(() => OptionsOf(services)));
	}

	/// <summary>
	/// Verifies that an extension that a host attaches without the option under an alias that was added by name stays the problem it was, with the message that tells the platform to attach it to: only an entry attached if present is moved
	/// to the platform of the alias.
	/// </summary>
	[Fact]
	public void AddExtension_WithoutTheOption_UnderAnAliasAddedByName_IsStillAProblem()
	{
		// Arrange
		ServiceCollection services = DriverScopes.Configure(static drivers =>
		{
			_ = drivers.AddAlias("lab_generic", "generic");
			DriverOperations.AddExtension(drivers, OTHER, "lab_generic", new StubExtension(KEY, "by alias"));
		});

		// Act
		IReadOnlyList<string> problems = DriverScopes.RegistryOf(services).VerifyExtensions();

		// Assert
		Assert.Equal(["The extension 'acme.first' is attached to the platform 'lab_generic', but the driver registered under that key describes the platform 'generic'. Attach it to 'generic'."], problems);
	}

	/// <summary>
	/// Verifies that an entry attached if present under an alias and an entry for the platform itself are one attachment when their values are equal, and a problem that the registry reports when they differ: the entry under the alias is never
	/// silently dropped or left to override the other.
	/// </summary>
	/// <param name="sameValue">Whether the two entries hold equal values.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void AddExtension_IfPresent_UnderAnAliasAndUnderThePlatform_IsOneAttachmentWhenEqualAndAProblemWhenNot(bool sameValue)
	{
		// Arrange
		ServiceCollection services = DriverScopes.Configure(drivers =>
		{
			_ = drivers.AddAlias("lab_generic", "generic");
			AttachIfPresent(drivers, "lab_generic", "one");
			AttachIfPresent(drivers, "generic", sameValue ? "one" : "two");
		});

		// Act
		IReadOnlyList<string> problems = DriverScopes.RegistryOf(services).VerifyExtensions();

		// Assert
		Assert.Equal(sameValue ? [] : ["Two different values are attached to the extension 'acme.first' of the platform 'generic'. Attach one of them, or use UpdatePlatformExtension to choose."], problems);
	}

	#endregion
}
