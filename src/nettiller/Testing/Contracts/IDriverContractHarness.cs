// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing.Contracts;

/// <summary>
/// What a driver supplies to <see cref="DriverContractScenarios"/>: its descriptor, the registry that holds its driver, what it declares about itself, and the scripted data that the scenarios that need a device or a
/// text use.
/// </summary>
/// <remarks>
/// <para>
/// A harness describes one platform. It is created for one scenario and disposed after it, so it may own what its scripted devices need. The scenarios read only public members of the library: the descriptor and the
/// registry, so a driver package (a driver that is not part of the library) runs the same suite as the built-in drivers.
/// </para>
/// <para>
/// <see cref="Descriptor"/> is the description the driver is built on, and <see cref="Registry"/> is the registry that holds the driver under the keys of that description: the registry of a host that registered it,
/// or one that a test helper builds with the driver added. They are separate members so that a descriptor that does not validate is reported with its violations, where a registry could not hold
/// a driver for it at all.
/// </para>
/// </remarks>
public interface IDriverContractHarness : IAsyncDisposable
{
	/// <summary>Gets what the driver declares about itself.</summary>
	/// <value>The capabilities; they do not change during the life of the harness.</value>
	DriverContractCapabilities Capabilities { get; }

	/// <summary>Gets the description of the platform the driver is built on.</summary>
	/// <value>The descriptor; the registry answers the same platform under its name and its aliases.</value>
	PlatformDescriptor Descriptor { get; }

	/// <summary>Gets the registry that holds the driver.</summary>
	/// <value>A registry that holds the driver under the keys of the descriptor, and the file-transfer command set the descriptor names, if it names one.</value>
	DeviceDriverRegistry Registry { get; }

	/// <summary>Gets the texts the prompt rules of the descriptor are checked against.</summary>
	/// <value>The prompts of each mode and the texts that are not prompts; empty when the harness has none, which ends the prompt scenario as not applicable.</value>
	IReadOnlyList<DriverPromptSample> PromptSamples { get; }

	/// <summary>Gets the template platforms for which the host has parsing templates.</summary>
	/// <value>
	/// The names, compared without regard to case, or <see langword="null"/> when the harness does not know them. With the names, the scenario also checks that the template platforms of each device type reach
	/// templates when the platform declares templates, and none when it declares none; without them it checks the shape of the lookup only.
	/// </value>
	IReadOnlyCollection<string>? TemplatePlatforms { get; }

	/// <summary>Gets the scripted devices that play the platform, with the budget of each.</summary>
	/// <value>One sample per device type key whose session costs differ; empty when the harness has no scripted device, which ends the setup scenario as not applicable.</value>
	IReadOnlyList<DriverSetupSample> SetupSamples { get; }
}
