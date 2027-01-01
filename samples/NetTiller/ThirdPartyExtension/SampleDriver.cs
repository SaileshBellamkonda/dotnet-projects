// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Sample;

/// <summary>
/// The description of the platform that is reached over the sample transport: a shell with a prompt that ends in a common terminator, no modes, no setup, no configuration mode and no commit, plus the data the seams of the
/// product read from a platform.
/// </summary>
/// <remarks>
/// <para>
/// The descriptor lists no protocol: a platform is reached over any session protocol whose login style it accepts (<see cref="PlatformDescriptor.AcceptedLogins"/>, which is the login of the transport by default, as the sample
/// transport has), so the only key the platform has is its name (<see cref="SampleNames.DEVICE_TYPE"/>), reached by a credential domain that selected the sample transport or any other protocol that authenticates in the transport. The prompt is any line that ends in <c>#</c>, <c>&gt;</c>, <c>$</c> or <c>%</c> followed by blanks, which is what a
/// <see cref="LoopbackDevice"/> prints; the device is left by the logout command <see cref="LoopbackDevice.LOGOUT_COMMAND"/>, which is also the default of the terminal specification.
/// </para>
/// <para>
/// Three more things ride on the descriptor. <see cref="ConfigRetrievalSpec"/> names the command that shows the configuration, which <c>GetConfigAsync</c> sends. <see cref="PlatformDescriptor.FileTransferPlatform"/> names the
/// file-transfer command set (<see cref="LoopbackFileTransferCommandSet"/>), which the sample registers next to the driver. And <see cref="PlatformDescriptor.WithExtension"/> attaches the port-state profile of
/// <c>NetTiller.Profiles</c>, the data that the port-down use case reads: a package that owns the descriptor attaches the profile here, while a package that adds a profile to a platform it does not own calls
/// <c>AddPortStateProfile</c> in the drivers scope.
/// </para>
/// </remarks>
internal static class SamplePlatform
{
	/// <summary>The name of the platform.</summary>
	internal const string NAME = "loopback";

	/// <summary>The command that shows the running configuration.</summary>
	internal const string RUNNING_CONFIG_COMMAND = "show running-config";

	// Declared before the descriptor: static initializers run in the order of the text, and the descriptor reads the profile.
	private static PortStateProfile PortState { get; } = new()
	{
		StatusCommand = "show interface {interface}",
		DiagnosticCommands = ["show interface {interface}"],
		AdminDownPatterns = ["is administratively down"],
		OperUpPatterns = ["line protocol is up"],
		OperDownPatterns = ["line protocol is down"],
		NotFoundPatterns = ["Invalid interface"],

		// The platform has no configuration mode, so the profile reads the state of a port and does not change it.
		SupportsRemediation = false,
	};

	/// <summary>Gets the description of the platform.</summary>
	/// <value>An immutable descriptor that validates clean.</value>
	internal static PlatformDescriptor Descriptor { get; } = new PlatformDescriptor
	{
		Name = NAME,
		Terminal = new TerminalSpec { LogoutCommand = LoopbackDevice.LOGOUT_COMMAND },
		Prompt = new PromptSpec
		{
			Terminators = ["#", ">", "$", "%"],
			Pattern = @"[#>$%][ \t]*\z",
		},
		Retrieval = new ConfigRetrievalSpec { RunningCommand = RUNNING_CONFIG_COMMAND },
		FileTransferPlatform = LoopbackFileTransferCommandSet.NAME,
	}.WithExtension(PortState);
}

/// <summary>
/// The driver of the sample platform: its description, and a preparation of the session that is written out with the members a driver author gets from <see cref="DeviceDriver"/>, so every other behaviour is the base one that
/// reads the descriptor.
/// </summary>
/// <remarks>
/// The registry creates a new driver for every session; the factory the sample registers does not share an instance. The preparation does what the base implementation does for this platform (read up to the first prompt, make
/// it the base prompt, run the setup steps of the description), and it shows how a driver reuses a flow of the description (<see cref="DeviceDriver.RunSetupAsync"/>) and fails a read that reached the output limit
/// (<see cref="DeviceDriver.RequireComplete"/>) from another assembly, with no grant of internals.
/// </remarks>
internal sealed class SampleDriver : DeviceDriver
{
	/// <summary>Initializes a new instance of the <see cref="SampleDriver"/> class.</summary>
	internal SampleDriver()
		: base(SamplePlatform.Descriptor)
	{
	}

	/// <summary>Prepares the session: finds the first prompt, makes it the base prompt, and runs the setup steps of the description.</summary>
	/// <param name="context">What the hook can do to the session.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> representing the asynchronous operation.</returns>
	protected override async ValueTask PrepareAsync(DriverContext context, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(context);

		RequireComplete(context, await context.ReadUntilAsync(DriverRead.ToPrompt(Descriptor.Timing.PreparationTimeout), cancellationToken).ConfigureAwait(false));
		_ = await context.RebasePromptAsync(cancellationToken).ConfigureAwait(false);
		await RunSetupAsync(context, cancellationToken).ConfigureAwait(false);
	}
}
