// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// Tests that the members added so that a driver package can take its configuration rules out again are exactly the two a package needs and nothing more: the verb that removes a volatile-line rule of a config family, the opener of the configuration-rules
/// scope on the drivers scope, and the internal removal of the rule registry that stays out of reach.
/// </summary>
/// <remarks>
/// The members are pinned by name, shape and access with literal expectations, as the authoring surface of a driver is: widening the surface later is not a breaking change while narrowing it is.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConfigFamilyRuleRemovalSurfaceTests
{
	private const BindingFlags DECLARED = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

	/// <summary>
	/// Verifies that the verb that removes a volatile-line rule of a family is one public static extension method of the configuration verbs, on the configuration-rules scope, taking the rule and returning the scope.
	/// </summary>
	[Fact]
	public void RemoveFamilyVolatileLineRule_IsOnePublicStaticExtensionOnTheConfigurationRulesScope()
	{
		// Act
		MethodInfo verb = Assert.Single(typeof(ConfigBuilderExtensions).GetMethods(DECLARED), static method => method.Name == "RemoveFamilyVolatileLineRule");
		ParameterInfo[] parameters = verb.GetParameters();

		// Assert
		Assert.True(verb.IsPublic);
		Assert.True(verb.IsStatic);
		Assert.True(verb.IsDefined(typeof(System.Runtime.CompilerServices.ExtensionAttribute), inherit: false));
		Assert.Equal(typeof(IConfigRulesBuilder), verb.ReturnType);
		Assert.Equal([typeof(IConfigRulesBuilder), typeof(FamilyVolatileLineRule)], parameters.Select(static parameter => parameter.ParameterType));
		Assert.Equal(["builder", "rule"], parameters.Select(static parameter => parameter.Name));
	}

	/// <summary>
	/// Verifies that the opener of the configuration-rules scope on the drivers scope is one public static extension method of the drivers verbs, taking the callback and returning the drivers scope.
	/// </summary>
	[Fact]
	public void ConfigureConfigRules_OnTheDriversScope_IsOnePublicStaticExtensionTakingACallback()
	{
		// Act
		MethodInfo opener = Assert.Single(typeof(DriversBuilderExtensions).GetMethods(DECLARED), static method => method.Name == "ConfigureConfigRules");
		ParameterInfo[] parameters = opener.GetParameters();

		// Assert
		Assert.True(opener.IsPublic);
		Assert.True(opener.IsStatic);
		Assert.True(opener.IsDefined(typeof(System.Runtime.CompilerServices.ExtensionAttribute), inherit: false));
		Assert.Equal(typeof(IDriversBuilder), opener.ReturnType);
		Assert.Equal([typeof(IDriversBuilder), typeof(Action<IConfigRulesBuilder>)], parameters.Select(static parameter => parameter.ParameterType));
		Assert.Equal(["drivers", "configure"], parameters.Select(static parameter => parameter.Name));
	}

	/// <summary>
	/// Verifies that the removal of the rule registry stays internal, and that the scope that the opener hands out is an internal type: a package reaches the registry and the scope through the public verbs only.
	/// </summary>
	[Fact]
	public void RemoveFamilyVolatile_OnTheRuleRegistry_IsInternalAndTheScopeTypeIsNotExported()
	{
		// Act
		MethodInfo removal = Assert.Single(typeof(ConfigRuleRegistry).GetMethods(DECLARED), static method => method.Name == "RemoveFamilyVolatile");

		// Assert
		Assert.True(removal.IsAssembly);
		Assert.False(removal.IsPublic);
		Assert.Equal(typeof(bool), removal.ReturnType);
		Assert.False(typeof(ConfigRuleRegistry).IsPublic);
		Assert.False(typeof(ConfigRulesBuilder).IsPublic);
	}
}
