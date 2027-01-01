// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.DTFx;

/// <summary>The condition the port under test starts in.</summary>
internal enum PortCondition
{
	/// <summary>Administratively up with a carrier.</summary>
	Up,

	/// <summary>Administratively down (somebody shut it down).</summary>
	AdminDown,

	/// <summary>Administratively up and without a carrier: the port PortDown exists for.</summary>
	OperDown,

	/// <summary>Shut down by the platform for a violation.</summary>
	ErrDisabled,
}

/// <summary>
/// One simulated device of the PortDown matrix with everything a scenario touches: the interface state, the names of its ports, the log of what it was sent, its faults, and
/// the scripted SSH server that serves it. Every row of the matrix gets its own rig, so rows can never see each other's state.
/// </summary>
/// <remarks>
/// The device has two ports: the one under test (<see cref="PortPlatformCase.LongName"/>) in the given <see cref="PortCondition"/>, and a protected one
/// (<see cref="PortPlatformCase.ProtectedName"/>, a management or loopback name the built-in deny list protects) that is operationally down.
/// </remarks>
internal sealed class PortRig : IAsyncDisposable
{
	private static readonly TimeSpan _recoveryTimeout = TimeSpan.FromSeconds(2);

	private static readonly TimeSpan _recoveryInterval = TimeSpan.FromMilliseconds(500);

	private PortRig(PortPlatformCase platform, InMemoryInterfaceState state, InterfaceNameMap names)
	{
		Platform = platform;
		State = state;
		Names = names;
	}

	/// <summary>Gets the platform.</summary>
	public PortPlatformCase Platform { get; }

	/// <summary>Gets the interface table of the device.</summary>
	public InMemoryInterfaceState State { get; }

	/// <summary>Gets the names the device's CLI accepts for its ports.</summary>
	public InterfaceNameMap Names { get; }

	/// <summary>Gets what the device was sent.</summary>
	public PortDeviceLog Log { get; } = new();

	/// <summary>Gets the faults the device injects; set them before the orchestration starts.</summary>
	public PortFaults Faults { get; } = new();

	/// <summary>Gets the SSH server that plays the device.</summary>
	public ScriptedSshServer Server { get; private set; } = null!;

	/// <summary>Gets a target for the device, naming its device type (<see langword="null"/> to make the orchestration detect it).</summary>
	/// <param name="named">Whether the target names the device type of the platform.</param>
	/// <returns>The target.</returns>
	public DeviceTargetV2 Target(bool named = true) => new($"sim-{Platform.Key}-{Server.Port}", ScriptedSshServer.Host, Server.Port, named ? Platform.DeviceType : null);

	/// <summary>Creates a rig.</summary>
	/// <param name="platform">The platform.</param>
	/// <param name="condition">The condition the port under test starts in.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the rig; the caller disposes it.</returns>
	public static async Task<PortRig> CreateAsync(PortPlatformCase platform, PortCondition condition = PortCondition.OperDown, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(platform);

		InMemoryInterfaceState state = new();
		InterfaceNameMap names = new();
		names.Add(platform.LinuxName, platform.LongName, platform.ShortName is null ? [] : [platform.ShortName]);
		names.Add(platform.ProtectedLinuxName, platform.ProtectedName);

		_ = state.AddPort(platform.LinuxName, adminUp: condition != PortCondition.AdminDown);
		_ = state.AddPort(platform.ProtectedLinuxName);
		state.SetCarrier(platform.ProtectedLinuxName, present: false);
		switch (condition)
		{
			case PortCondition.OperDown:
				state.SetCarrier(platform.LinuxName, present: false);
				break;
			case PortCondition.ErrDisabled:
				state.SetErrDisabled(platform.LinuxName, errDisabled: true);
				break;
		}

		PortRig rig = new(platform, state, names);
		rig.Server = await ScriptedSshServer.StartAsync(SimulatedPortDevices.Ports(platform, state, names, rig.Log, rig.Faults), new ScriptedServerOptions { AcceptsLoginOptions = platform.AcceptsLoginOptions }, cancellationToken: cancellationToken);
		return rig;
	}

	/// <summary>
	/// Builds the input of a run that remediates (it does not diagnose: a test that looks at the diagnostics asks for them) with short timers: no hold-down, no bounce delay and no
	/// stabilization (a test that needs one sets it), and a two second recovery window polled every half second. The input allows the platform's bounce the way a caller must (an
	/// allow pattern for Linux, the shared-candidate opt-in for Junos).
	/// </summary>
	/// <param name="interfaces">The interfaces to look at.</param>
	/// <returns>The input.</returns>
	public PortDownInputV2 Input(params IReadOnlyList<string> interfaces) => new(Target(), interfaces)
	{
		Actions = PortDownActions.Remediate,
		HoldDown = TimeSpan.Zero,
		BounceDelay = TimeSpan.Zero,
		StabilizationPeriod = TimeSpan.Zero,
		RecoveryTimeout = _recoveryTimeout,
		RecoveryInterval = _recoveryInterval,
		AllowPatterns = Platform.NeedsAllow ? [$"^{Regex.Escape(Platform.LongName)}$"] : null,
		AllowSharedCandidateCommit = Platform.NeedsOptIn,
		Retry = DtfxOperations.Retry(1),
	};

	/// <inheritdoc/>
	public ValueTask DisposeAsync() => Server.DisposeAsync();
}
