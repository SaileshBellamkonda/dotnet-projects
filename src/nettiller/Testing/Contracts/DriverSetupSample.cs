// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing.Contracts;

/// <summary>
/// One scripted device that plays a platform on a fake clock, with the budget a session over it may cost.
/// </summary>
/// <remarks>
/// A platform has one sample for each pair of device type and session protocol whose session costs differ: <c>cisco_ios</c> over SSH and over Telnet open differently, so each has its own device and its own budget. The scenario opens a
/// <see cref="DeviceSession"/> over the transport the sample returns, with the registry of the harness, and measures the fake clock between the stages of the session.
/// </remarks>
public sealed record DriverSetupSample
{
	/// <summary>Gets the device type the session is opened with.</summary>
	/// <value>A key the registry of the harness holds, for example <c>acme_os</c>.</value>
	public required string DeviceType { get; init; }

	/// <summary>Gets the description of the session protocol that the scripted device stands in for.</summary>
	/// <value>The descriptor <see cref="ContractProtocols.SshLike"/> by default. <see cref="ContractProtocols.TelnetLike"/> opens the session as a Telnet domain does (a login dialog in the session); the descriptor of any other protocol opens it by the login style that the descriptor declares.</value>
	public TransportDescriptor Protocol { get; init; } = ContractProtocols.SshLike;

	/// <summary>Gets the function that creates the scripted device.</summary>
	/// <value>
	/// A function that returns a connected transport that plays the platform. The transport must wait on the clock it is given, not on the real clock: when a wait has nothing to read it advances the clock by what
	/// the wait would have taken, as a scripted device of a test project does. The session owns the transport and disposes it.
	/// </value>
	public required Func<ManualTimeProvider, IDeviceTransport> OpenDevice { get; init; }

	/// <summary>Gets a command the device answers, run once after the session is open.</summary>
	/// <value>A read-only command, for example <c>show version</c>.</value>
	public required string Command { get; init; }

	/// <summary>Gets whether the session can enter the configuration mode of the device without a secret or a privilege the script does not give it.</summary>
	/// <value><see langword="false"/> by default: the enter and leave stages are skipped.</value>
	public bool HasConfigMode { get; init; }

	/// <summary>Gets the login password the scripted device accepts.</summary>
	/// <value>A test password; <c>login-p4ssword</c> by default.</value>
	public string Password { get; init; } = "login-p4ssword";

	/// <summary>Gets the enable secret the scripted device accepts.</summary>
	/// <value>A test secret; <c>s3cret</c> by default.</value>
	public string? PrivilegedModeSecret { get; init; } = "s3cret";

	/// <summary>Gets what the session may cost on the fake clock.</summary>
	/// <value>The budget; zero for every stage by default.</value>
	public DriverSetupBudget Budget { get; init; } = new();
}
