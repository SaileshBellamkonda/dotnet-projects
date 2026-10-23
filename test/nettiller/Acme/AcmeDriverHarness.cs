// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Acme;

/// <summary>
/// What the Acme driver supplies to the driver contract of the test kit: its descriptor, a registry that holds the driver the way a package registers it, the prompts of its modes, and two scripted devices (one reached over
/// a transport that authenticates, one behind a login dialog).
/// </summary>
internal sealed class AcmeDriverHarness : IDriverContractHarness
{
	/// <inheritdoc/>
	public DriverContractCapabilities Capabilities { get; } = new() { HasTemplates = false, HasFileTransfer = false };

	/// <inheritdoc/>
	public PlatformDescriptor Descriptor => AcmePlatform.Descriptor;

	/// <inheritdoc/>
	public DeviceDriverRegistry Registry { get; } = AcmeDriverRegistry.Build();

	/// <inheritdoc/>
	public IReadOnlyList<DriverPromptSample> PromptSamples { get; } =
	[
		new DriverPromptSample { Text = AcmePlatform.USER_PROMPT, Mode = PlatformMode.User },
		new DriverPromptSample { Text = AcmePlatform.ENABLE_PROMPT, Mode = PlatformMode.Enable },
		new DriverPromptSample { Text = AcmePlatform.CONFIG_PROMPT, Mode = PlatformMode.Config },
		new DriverPromptSample { Text = "Acme CLI 1.0 (c) the Acme tests", IsPrompt = false },
	];

	/// <inheritdoc/>
	public IReadOnlyCollection<string>? TemplatePlatforms { get; } = [];

	/// <inheritdoc/>
	public IReadOnlyList<DriverSetupSample> SetupSamples { get; } =
	[
		new DriverSetupSample
		{
			DeviceType = AcmePlatform.NAME,
			OpenDevice = static clock => new AcmeDriverDevice(clock),
			Command = AcmePlatform.VERSION_COMMAND,
			HasConfigMode = true,
		},
		new DriverSetupSample
		{
			DeviceType = AcmePlatform.NAME,
			Protocol = TransportDescriptor.ForTelnetLike(),
			OpenDevice = static clock => new AcmeDriverDevice(clock, loginDialog: true),
			Command = AcmePlatform.VERSION_COMMAND,
			HasConfigMode = true,
		},
	];

	/// <inheritdoc/>
	public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}

/// <summary>
/// The registry of the Acme driver: the built-in drivers and the driver of the Acme platform, registered the way a package registers a driver, through the drivers scope.
/// </summary>
internal static class AcmeDriverRegistry
{
	/// <summary>Builds a registry that holds the Acme driver beside the built-in drivers.</summary>
	/// <returns>The registry.</returns>
	internal static DeviceDriverRegistry Build() => TestRegistries.Build(static drivers => drivers.AddDriver(AcmePlatform.Descriptor, static () => new AcmeDriver()));
}
