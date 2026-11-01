// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0001 // The tests compare the default verbs with the verbs of the experimental package.

using GoldBull.NetTiller.Drivers.Templates;

namespace GoldBull.NetTiller.Drivers;

/// <summary>
/// Tests that the verbs of the umbrella that add the defaults add nothing of the experimental Huawei package (no platform key, no detection signature and no template), and that a host adds them with the verbs of the package.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class UmbrellaExperimentalTests
{
	private static readonly string[] _experimentalKeys = ["huawei", "huawei_vrp", "huawei_vrpv8"];

	private static readonly string[] _experimentalPlatforms = ["huawei_vrp", "huawei_vrpv8"];

	/// <summary>Verifies that a host with the default drivers has no platform key of an experimental package and no detection signature of one, so a detection cannot report it.</summary>
	[Fact]
	public void AddDefaultDrivers_OnAHost_AddsNoKeyAndNoDetectionSignatureOfAnExperimentalPackage()
	{
		// Arrange
		DeviceDriverRegistry explicitly = Registry(static drivers => drivers.AddHuaweiDrivers());
		string[] experimentalSignatures = [.. _experimentalKeys.SelectMany(key => Signatures(explicitly, key))];

		// Act
		DeviceDriverRegistry defaults = Registry(static drivers => drivers.AddDefaultDrivers());

		// Assert
		Assert.NotEmpty(experimentalSignatures);
		Assert.All(_experimentalKeys, key => Assert.False(defaults.IsSupported(key), key));
		Assert.Empty(defaults.DeviceTypes.SelectMany(key => Signatures(defaults, key)).Intersect(experimentalSignatures, StringComparer.Ordinal));
	}

	/// <summary>Verifies that the verbs of the packages add the experimental drivers next to the default ones, and that the verb that removes the defaults leaves them.</summary>
	[Fact]
	public void RemoveDefaultDrivers_AfterTheExperimentalVerbs_LeavesTheExperimentalDrivers()
	{
		// Act
		DeviceDriverRegistry added = Registry(static drivers => drivers.AddDefaultDrivers().AddHuaweiDrivers());
		DeviceDriverRegistry removed = Registry(static drivers => drivers.AddDefaultDrivers().AddHuaweiDrivers().RemoveDefaultDrivers());

		// Assert
		Assert.All(_experimentalKeys, key => Assert.True(added.IsSupported(key), key));
		Assert.All(_experimentalKeys, key => Assert.True(removed.IsSupported(key), key));
		Assert.False(removed.IsSupported("cisco_ios"));
	}

	/// <summary>Verifies that no pack that the default templates add serves a platform of an experimental package, and that the verbs of the packages add packs that do.</summary>
	[Fact]
	public void AddDefaultTemplates_OnABuilder_AddsNoTemplateOfAnExperimentalPackage()
	{
		// Arrange
		StoringTemplatesBuilder defaults = new();
		StoringTemplatesBuilder explicitly = new();

		// Act
		_ = defaults.AddDefaultTemplates();
		_ = explicitly.AddHuaweiTemplates();

		// Assert
		string[] served = [.. defaults.Packs.SelectMany(static pack => pack.Platforms)];
		Assert.NotEmpty(served);
		Assert.Empty(served.Intersect(_experimentalPlatforms, StringComparer.Ordinal));
		Assert.Empty(defaults.Packs.Select(static pack => pack.Id).Intersect(explicitly.Packs.Select(static pack => pack.Id), StringComparer.Ordinal));
		Assert.NotEmpty(explicitly.Packs.SelectMany(static pack => pack.Platforms).Intersect(_experimentalPlatforms, StringComparer.Ordinal));
	}

	private static DeviceDriverRegistry Registry(Action<IDriversBuilder> configure)
	{
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureDrivers(configure);
		using ServiceProvider provider = services.BuildServiceProvider();
		return provider.GetRequiredService<DeviceDriverRegistry>();
	}

	private static IEnumerable<string> Signatures(DeviceDriverRegistry registry, string key)
	{
		Assert.True(registry.TryGetPlatform(key, out PlatformDescriptor? platform), key);
		return platform!.Detection.Select(static signature => signature.Command + "|" + signature.Pattern);
	}
}
