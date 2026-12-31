// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.DTFx;

/// <summary>
/// One simulated vendor device of the hybrid PortDown suite, with the interface state of its port taken from a real kernel: the same renderers, wrappers, log and faults as <see cref="PortRig"/>, a
/// <see cref="ContainerLabInterfaceState"/> in place of the in-memory table, and the two ends of a veth link the test owns (<see cref="Link"/>).
/// </summary>
/// <remarks>
/// <para>
/// The vendor CLI is the in-process scripted SSH server on 127.0.0.1, so NetTiller needs no published port; the port under test is the device end of <see cref="Link"/> (<c>ethK</c> on the device
/// node), reached through the platform's own name for it (<see cref="PortName"/>: <c>GigabitEthernet0/1</c>, or <c>ethK</c> itself for Linux and VyOS, which print Linux names). A condition is
/// arranged in the kernel before the rig is returned and checked by reading the kernel back: <see cref="PortCondition.OperDown"/> is the peer end taken down, a genuine loss of carrier.
/// The rig has no err-disabled condition (the kernel has none) and no <see cref="PortRig.State"/> to flip: a test that wants the port to recover or drop acts on the peer, through <see cref="Link"/>.
/// </para>
/// <para>
/// What a scenario asserts about the end of a run is read from the kernel by an independent command (<see cref="ReadDeviceAsync"/>, <see cref="ReadPeerAsync"/>), never from this rig's cached state.
/// </para>
/// </remarks>
internal sealed class KernelPortRig : IAsyncDisposable
{
	// The recovery window of a run that is expected to recover: the poll ends as soon as the port is up, so a long window costs nothing, and an exec that is slow under load cannot expire it.
	private static readonly TimeSpan _recoveryTimeout = TimeSpan.FromSeconds(30);

	private static readonly TimeSpan _recoveryInterval = TimeSpan.FromMilliseconds(500);

	private KernelPortRig(PortPlatformCase platform, LinkWithPeer link, ContainerLabInterfaceState state, InterfaceNameMap names, string portName)
	{
		Platform = platform;
		Link = link;
		State = state;
		Names = names;
		PortName = portName;
	}

	/// <summary>Gets the platform.</summary>
	public PortPlatformCase Platform { get; }

	/// <summary>Gets the two ends of the veth link the test owns.</summary>
	public LinkWithPeer Link { get; }

	/// <summary>Gets the interface state behind the device: the kernel of the device node.</summary>
	public ContainerLabInterfaceState State { get; }

	/// <summary>Gets the names the device's CLI accepts for its port.</summary>
	public InterfaceNameMap Names { get; }

	/// <summary>Gets the name the platform's CLI uses for the port under test.</summary>
	public string PortName { get; }

	/// <summary>Gets what the device was sent.</summary>
	public PortDeviceLog Log { get; } = new();

	/// <summary>Gets the faults the device injects; set them before the orchestration starts.</summary>
	public PortFaults Faults { get; } = new();

	/// <summary>Gets the SSH server that plays the device.</summary>
	public ScriptedSshServer Server { get; private set; } = null!;

	/// <summary>Creates a rig: takes the next link of the lab, arranges the condition of the port in the kernel, and starts the device.</summary>
	/// <param name="lab">The lab.</param>
	/// <param name="platform">The platform.</param>
	/// <param name="condition">The condition the port starts in.</param>
	/// <param name="snapshotLifetime">The lifetime of the state's snapshot; <see langword="null"/> for the default.</param>
	/// <param name="cancellationToken">A token that abandons the call.</param>
	/// <returns>The rig; the caller disposes it.</returns>
	/// <exception cref="NotSupportedException">The condition is <see cref="PortCondition.ErrDisabled"/>, which the kernel does not have.</exception>
	public static async Task<KernelPortRig> CreateAsync(KernelLab lab, PortPlatformCase platform, PortCondition condition = PortCondition.OperDown, TimeSpan? snapshotLifetime = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(lab);
		ArgumentNullException.ThrowIfNull(platform);

		if (condition == PortCondition.ErrDisabled)
		{
			throw new NotSupportedException("The kernel has no err-disabled state: that condition exists only in the in-memory rig.");
		}

		LinkWithPeer link = lab.NextLink();
		bool printsLinuxNames = platform.Dialect is PortDialect.VyOs or PortDialect.Linux;
		string portName = printsLinuxNames ? link.DeviceInterface : platform.LongName;
		InterfaceNameMap names = new();
		_ = names.Add(link.DeviceInterface, portName, printsLinuxNames || platform.ShortName is null ? [] : [platform.ShortName]);

		await ArrangeAsync(link, condition, cancellationToken);
		ContainerLabInterfaceState state = new(lab.Exec, lab.DeviceNode, snapshotLifetime: snapshotLifetime);
		KernelPortRig rig = new(platform, link, state, names, portName);
		rig.Server = await ScriptedSshServer.StartAsync(SimulatedPortDevices.Ports(platform, state, names, rig.Log, rig.Faults), cancellationToken: cancellationToken);
		return rig;
	}

	/// <summary>Gets a target for the device, naming its device type (<see langword="null"/> to make the orchestration detect it).</summary>
	/// <param name="named">Whether the target names the device type of the platform.</param>
	/// <returns>The target.</returns>
	public DeviceTargetV2 Target(bool named = true) => new($"sim-{Platform.Key}-{Server.Port}", ScriptedSshServer.Host, Server.Port, named ? Platform.DeviceType : null);

	/// <summary>
	/// Builds the input of a run that remediates, with no hold-down, no bounce delay and no stabilization (a scenario that needs one sets it), and a recovery window of thirty seconds polled every half
	/// second. The input allows the platform's bounce the way a caller must (an allow pattern for Linux, the shared-candidate opt-in for Junos).
	/// </summary>
	/// <param name="interfaces">The interfaces to look at; the port under test by default.</param>
	/// <returns>The input.</returns>
	public PortDownInputV2 Input(params IReadOnlyList<string> interfaces) => new(Target(), interfaces.Count == 0 ? [PortName] : interfaces)
	{
		Actions = PortDownActions.Remediate,
		HoldDown = TimeSpan.Zero,
		BounceDelay = TimeSpan.Zero,
		StabilizationPeriod = TimeSpan.Zero,
		RecoveryTimeout = _recoveryTimeout,
		RecoveryInterval = _recoveryInterval,
		AllowPatterns = Platform.NeedsAllow ? [$"^{Regex.Escape(PortName)}$"] : null,
		AllowSharedCandidateCommit = Platform.NeedsOptIn,
		Retry = DtfxOperations.Retry(1),
	};

	/// <summary>Reads the device's end of the link from the kernel by an independent command (not through the cached state).</summary>
	/// <param name="cancellationToken">A token that abandons the call.</param>
	/// <returns>The status.</returns>
	public Task<InterfaceStatus> ReadDeviceAsync(CancellationToken cancellationToken = default) => Link.ReadDeviceAsync(cancellationToken);

	/// <summary>Reads the peer's end of the link from the kernel by an independent command.</summary>
	/// <param name="cancellationToken">A token that abandons the call.</param>
	/// <returns>The status.</returns>
	public Task<InterfaceStatus> ReadPeerAsync(CancellationToken cancellationToken = default) => Link.ReadPeerAsync(cancellationToken);

	/// <summary>
	/// Waits until the device has sent the no-shutdown of the port to the kernel (the write has finished, the vendor CLI has not yet printed its prompt), then brings the peer end up: the remote fault
	/// clears while the orchestration is polling for the recovery. It gives up, naming the run, when the orchestration ends first.
	/// </summary>
	/// <param name="finished">The run, started and not yet awaited.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>A task that completes when the peer end is up.</returns>
	public async Task BringPeerUpWhenThePortIsEnabledAsync(Task<DtfxRun<PortDownResultV2>> finished, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(finished);

		Task enabled = State.WaitForAdminWriteAsync(Link.DeviceInterface, adminUp: true, cancellationToken: cancellationToken);
		if (await Task.WhenAny(enabled, finished) == finished)
		{
			DtfxRun<PortDownResultV2> run = await finished;
			throw new Xunit.Sdk.XunitException($"{Platform.Key}: the run ended before the no-shutdown reached the kernel: {run.State.OrchestrationStatus} {run.State.Output}; errors recorded by the scripted device: [{string.Join(" | ", Server.Errors)}]");
		}

		await Link.SetPeerAdminAsync(up: true, cancellationToken);
	}

	/// <inheritdoc/>
	public ValueTask DisposeAsync() => Server.DisposeAsync();

	private static async Task ArrangeAsync(LinkWithPeer link, PortCondition condition, CancellationToken cancellationToken)
	{
		InterfaceStatus expected;
		switch (condition)
		{
			case PortCondition.AdminDown:
				await link.SetPeerAdminAsync(up: true, cancellationToken);
				await link.SetDeviceAdminAsync(up: false, cancellationToken);
				expected = new InterfaceStatus(Exists: true, AdminUp: false, LowerUp: false);
				break;
			case PortCondition.OperDown:
				await link.SetDeviceAdminAsync(up: true, cancellationToken);
				await link.SetPeerAdminAsync(up: false, cancellationToken);
				expected = new InterfaceStatus(Exists: true, AdminUp: true, LowerUp: false);
				break;
			default:
				await link.SetDeviceAdminAsync(up: true, cancellationToken);
				await link.SetPeerAdminAsync(up: true, cancellationToken);
				expected = new InterfaceStatus(Exists: true, AdminUp: true, LowerUp: true);
				break;
		}

		// The kernel changes a veth end at once; the poll is for the failure message (and for a lab whose kernel does not behave that way).
		_ = await link.WaitForDeviceAsync(status => status == expected, $"{condition} ({expected})", cancellationToken);
	}
}
