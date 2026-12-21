// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Steps.Internal;

/// <summary>
/// The start-up check that the workflow steps of a host have a driver to work with: a driver of some platform with a shell beyond the generic one, which the library holds on its own.
/// </summary>
/// <remarks>
/// <para>
/// The library alone knows the generic platform and the platform of a device without a shell, which no session protocol reaches, so a host that registered no other driver can reach no device that has a CLI of its own. The check asks the driver registry that the container serves (the one that is built from the drivers
/// of the host, or the one the application registered) and passes when some key of it names a platform that has a shell and is not the generic one; an alias of the generic platform is no driver beyond it, because the check judges the platform a key names and not the key. A registry that
/// cannot be resolved holds no driver. The registration of the steps adds no driver itself, and forces neither the default drivers nor a driver of any package: the host chooses which drivers it needs with the verbs of the drivers scope.
/// </para>
/// <para>
/// The drivers are one set for the container, shared by every credential domain, so the check is the validation of options of a type of its own (<see cref="DriverRequirementOptions"/>), one unnamed instance for the container, which the host validates at its start
/// (<c>ValidateOnStart</c>), and a host with several credential domains is told once. A container that is built without a host never runs it. It does not touch the validation of <see cref="NetTillerOptions"/>, which stays the choice of the host
/// (<c>validateOptionsOnStart</c>). The text is fixed: it holds no value of the host.
/// </para>
/// </remarks>
/// <param name="services">The container, which is asked for the driver registry when the options are validated.</param>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Instantiated by the dependency injection container as an IValidateOptions<DriverRequirementOptions>.")]
internal sealed class DriverRequirement(IServiceProvider services) : IValidateOptions<DriverRequirementOptions>
{
	/// <summary>The fixed text of the failure.</summary>
	internal const string MISSING_MESSAGE = "The NetTiller workflow steps need a driver beyond the generic one, and only the generic drivers are registered. Register the drivers of the platforms of the host with ConfigureDrivers: the Add...Driver verbs, or AddDefaultDrivers.";

	/// <summary>The name of the platform that the library holds without any package, whose keys are no driver beyond it.</summary>
	private const string GENERIC_PLATFORM = "generic";

	/// <summary>Registers the check, and switches on the validation of its options at the start of the host.</summary>
	/// <param name="services">The service collection.</param>
	/// <exception cref="ArgumentNullException"><paramref name="services"/> is <see langword="null"/>.</exception>
	internal static void Add(IServiceCollection services)
	{
		ArgumentNullException.ThrowIfNull(services);

		services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<DriverRequirementOptions>, DriverRequirement>());
		_ = services.AddOptions<DriverRequirementOptions>().ValidateOnStart();
	}

	/// <inheritdoc/>
	public ValidateOptionsResult Validate(string? name, DriverRequirementOptions options) =>
		services.GetService<DeviceDriverRegistry>() is { } registry && HoldsDriverBeyondGeneric(registry) ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(MISSING_MESSAGE);

	// A key counts when the platform it names has a shell (accepts a login) and is not the generic one, so the alias of a host for the generic platform adds nothing. The keys are asked in order until one counts, and each lookup creates the driver of its registration once.
	private static bool HoldsDriverBeyondGeneric(DeviceDriverRegistry registry) =>
		registry.DeviceTypes.Any(deviceType => registry.TryGetPlatform(deviceType, out PlatformDescriptor? platform) && platform.AcceptedLogins.Count > 0 && !string.Equals(platform.Name, GENERIC_PLATFORM, StringComparison.Ordinal));
}
