// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.Drivers;

/// <summary>
/// Builds the driver registries that tests hand to the code under test, the way a host gets its registry: from <c>AddNetTiller().ConfigureDrivers(...)</c>, and registers a test host the same way.
/// </summary>
/// <remarks>
/// <para>
/// The registry builder is internal to NetTiller.Core, so a test outside it builds a registry with the verbs of the drivers scope, which is how a host customizes its drivers. <see cref="Build"/> starts from the built-in
/// drivers and every driver of the umbrella's vendor packages (<see cref="AddEveryDriver"/>), and applies the callback to them; the registry is the one the container resolves, so the test sees exactly what a client of that container would.
/// </para>
/// <para>
/// The registry is resolved and nothing else: the options of NetTiller are not validated, so a test that builds a registry on purpose with a problem in it (an extension that no driver takes) can still call
/// <see cref="DeviceDriverRegistry.VerifyExtensions"/> on it.
/// </para>
/// <para>
/// <see cref="AddNetTillerWithDefaultDrivers(IServiceCollection, Action{NetTillerOptions}, string)"/> is the registration of a test host that needs its container, not only the registry: it makes the calls a host makes, so the host holds every driver through the verbs that add them. Its name says "default drivers"; a test host holds the experimental ones as well. <see cref="AllDrivers"/> is the registry of every driver, built once from
/// <see cref="Build"/>.
/// </para>
/// </remarks>
public static class TestRegistries
{
	/// <summary>The owner of the drivers that the helpers of this class add: the name of the assembly of the test kit.</summary>
	public const string OWNER = "GoldBull.NetTiller.TestKit";

	/// <summary>The group of the drivers that the helpers of this class add.</summary>
	public const string GROUP = "Tests";

	/// <summary>Adds every driver of the vendor packages: the default drivers of the umbrella and the experimental ones, which the default verbs leave out.</summary>
	/// <param name="drivers">The drivers scope.</param>
	/// <returns>The same scope, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="drivers"/> is <see langword="null"/>.</exception>
	public static IDriversBuilder AddEveryDriver(this IDriversBuilder drivers)
	{
		ArgumentNullException.ThrowIfNull(drivers);

#pragma warning disable GBNP0001 // The tests cover the experimental drivers, which a host adds by name.
		return drivers.AddDefaultDrivers().AddHuaweiDrivers();
#pragma warning restore GBNP0001
	}

	/// <summary>Adds every template pack of the vendor packages: the default packs of the umbrella and the experimental ones, which the default verbs leave out.</summary>
	/// <param name="templates">The templates scope.</param>
	/// <returns>The same scope, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="templates"/> is <see langword="null"/>.</exception>
	/// <remarks>The experimental packs are added as a host adds them, by name, so they are explicit claims and not packs of a group.</remarks>
	public static ITemplatesBuilder AddEveryTemplate(this ITemplatesBuilder templates)
	{
		ArgumentNullException.ThrowIfNull(templates);

#pragma warning disable GBNP0001 // The tests cover the experimental pack, which a host adds by name.
		return templates.AddDefaultTemplates().AddHuaweiTemplates();
#pragma warning restore GBNP0001
	}

	/// <summary>Builds a driver registry from the built-in drivers, every driver of the vendor packages and a callback of the drivers scope.</summary>
	/// <param name="configure">The callback; it runs at once, against the drivers scope of a new <c>AddNetTiller()</c> registration, after every driver was added, so the verbs apply in the order they are written.</param>
	/// <returns>The registry that a container with those verbs resolves.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="configure"/> is <see langword="null"/>.</exception>
	/// <remarks>An exception from the callback reaches the caller unchanged. The registry starts from the built-in drivers and every driver of the vendor packages, which the call adds first inside the same callback, so a verb of the callback finds every driver, as it does in a host; the callback may remove them again, and the generic driver cannot be removed. A callback that adds some of them itself repeats a verb of the same owner, which is idempotent.</remarks>
	public static DeviceDriverRegistry Build(Action<IDriversBuilder> configure)
	{
		ArgumentNullException.ThrowIfNull(configure);

		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureDrivers(drivers =>
		{
			_ = drivers.AddEveryDriver();
			configure(drivers);
		});
		using ServiceProvider provider = services.BuildServiceProvider();
		return provider.GetRequiredService<DeviceDriverRegistry>();
	}

	/// <summary>Registers NetTiller for a test host and adds every driver to its drivers scope.</summary>
	/// <param name="services">The service collection of the host.</param>
	/// <param name="configure">Optional options callback, as <c>AddNetTiller</c> takes it.</param>
	/// <param name="serviceKey">Optional service key of a keyed credential domain, as <c>AddNetTiller</c> takes it.</param>
	/// <returns>The builder that <c>AddNetTiller</c> returned, so the host goes on configuring it.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="services"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="serviceKey"/> contains a slash; nothing is registered.</exception>
	/// <remarks>The call is <c>AddNetTiller(configure, serviceKey)</c> followed by <c>ConfigureDrivers(drivers => drivers.AddEveryDriver())</c>. The drivers are one set for the container, shared by every credential domain.</remarks>
	public static INetTillerBuilder AddNetTillerWithDefaultDrivers(this IServiceCollection services, Action<NetTillerOptions>? configure = null, string? serviceKey = null)
	{
		ArgumentNullException.ThrowIfNull(services);

		return services.AddNetTiller(configure, serviceKey).ConfigureDrivers(static drivers => drivers.AddEveryDriver());
	}

	/// <summary>Registers NetTiller for a test host from a configuration section and adds every driver to its drivers scope.</summary>
	/// <param name="services">The service collection of the host.</param>
	/// <param name="configurationSectionName">The configuration section name, for example <c>NetTiller</c>, as <c>AddNetTiller</c> takes it.</param>
	/// <param name="serviceKey">Optional service key of a keyed credential domain, as <c>AddNetTiller</c> takes it.</param>
	/// <param name="validateOptionsOnStart">When <see langword="true"/>, an invalid options instance fails application start instead of the first use, as <c>AddNetTiller</c> takes it.</param>
	/// <returns>The builder that <c>AddNetTiller</c> returned, so the host goes on configuring it.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="services"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="configurationSectionName"/> is <see langword="null"/> or blank, or <paramref name="serviceKey"/> contains a slash; nothing is registered.</exception>
	/// <remarks>The call is <c>AddNetTiller(configurationSectionName, serviceKey, validateOptionsOnStart)</c> followed by <c>ConfigureDrivers(drivers => drivers.AddEveryDriver())</c>; the container must provide <c>IConfiguration</c>, as for <c>AddNetTiller</c>. The drivers are one set for the container, shared by every credential domain.</remarks>
	public static INetTillerBuilder AddNetTillerWithDefaultDrivers(this IServiceCollection services, string configurationSectionName, string? serviceKey = null, bool validateOptionsOnStart = false)
	{
		ArgumentNullException.ThrowIfNull(services);

		return services.AddNetTiller(configurationSectionName, serviceKey, validateOptionsOnStart).ConfigureDrivers(static drivers => drivers.AddEveryDriver());
	}

	/// <summary>Adds a driver of the test's own making to the drivers scope.</summary>
	/// <param name="drivers">The drivers scope.</param>
	/// <param name="platform">The description of the platform; its name is the key of the driver.</param>
	/// <param name="factory">Creates a new driver for every session.</param>
	/// <returns>The same scope, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="drivers"/>, <paramref name="platform"/> or <paramref name="factory"/> is <see langword="null"/>.</exception>
	/// <remarks>The driver is added with the owner <see cref="OWNER"/>, as a verb of a package adds its drivers. A test that wants a driver the registry already holds under that key removes the built-in one first, or updates it. The registry reads the platform from the driver that <paramref name="factory"/> creates, not from <paramref name="platform"/>, so the factory has to create a driver that carries the same description: the protocols the driver supports are the transports of its own description.</remarks>
	public static IDriversBuilder AddDriver(this IDriversBuilder drivers, PlatformDescriptor platform, Func<DeviceDriver> factory)
	{
		ArgumentNullException.ThrowIfNull(drivers);
		ArgumentNullException.ThrowIfNull(platform);
		ArgumentNullException.ThrowIfNull(factory);

		return drivers.Add(OWNER, new DriverDefinition(GROUP, platform, _ => factory()));
	}

	/// <summary>Adds a driver with the behaviour of the generic driver of the library under a device type whose platform accepts a login dialog only, so that a credential domain that selected Telnet reaches it and one that selected SSH is refused.</summary>
	/// <param name="drivers">The drivers scope.</param>
	/// <param name="deviceType">The name of the platform, which is the key of the driver.</param>
	/// <returns>The same scope, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="drivers"/> or <paramref name="deviceType"/> is <see langword="null"/>.</exception>
	/// <remarks>It is the registration a host makes for a device behind a terminal server that speaks Telnet: the session protocol of the credential domain decides whether the key may be used, and the gate of the Telnet package decides whether Telnet is allowed.</remarks>
	public static IDriversBuilder AddTelnetGenericDriver(this IDriversBuilder drivers, string deviceType)
	{
		ArgumentNullException.ThrowIfNull(drivers);
		ArgumentNullException.ThrowIfNull(deviceType);

		AllDrivers.Registry.TryGetPlatform("generic", out PlatformDescriptor? generic);
		PlatformDescriptor platform = generic! with { Name = deviceType, Aliases = [], AcceptedLogins = [TransportLoginStyle.InBandDialog] };
		return drivers.Add(OWNER, new DriverDefinition(GROUP, platform, static description => new DescriptionDriver(description)));
	}

	/// <summary>A driver that is nothing but its description: every behaviour is the base one, as the behaviour of the generic driver is, and the protocols it accepts are those whose login style the description lists.</summary>
	/// <param name="description">The description of the platform.</param>
	private sealed class DescriptionDriver(PlatformDescriptor description) : DeviceDriver(description);
}
