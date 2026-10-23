// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.Fixtures;

/// <summary>
/// One simulated device behind one SSH connection: a uniform view over the different <c>*Script</c> transcript simulators, so the
/// server and the tests do not need to know which platform they talk to.
/// </summary>
/// <param name="attach">Creates the transport that plays the device on a fake clock.</param>
/// <param name="applied">Reads every configuration line the device accepted (in a commit model: the candidate and the running configuration).</param>
/// <param name="running">Reads the configuration lines that are active (in a commit model: only what a commit activated).</param>
/// <param name="commits">Reads the commit commands the device executed; empty for platforms without a commit model.</param>
/// <param name="saves">Reads how many times the device saved its configuration.</param>
/// <param name="loggedOut">Reads whether the device saw a logout.</param>
/// <param name="outputs">The canned command outputs of the device, keyed by full command; the device answers a command from this map.</param>
/// <param name="rejected">The configuration lines the device refuses; <see langword="null"/> when the simulator has no such list.</param>
internal sealed class ScriptedDevice(
	Func<ManualTimeProvider, ScriptedDeviceTransport> attach,
	Func<IReadOnlyList<string>> applied,
	Func<IReadOnlyList<string>> running,
	Func<IReadOnlyList<string>> commits,
	Func<int> saves,
	Func<bool> loggedOut,
	IDictionary<string, string[]> outputs,
	ISet<string>? rejected)
{
	private readonly Func<ManualTimeProvider, ScriptedDeviceTransport> _attach = attach;

	private readonly Func<IReadOnlyList<string>> _applied = applied;

	private readonly Func<IReadOnlyList<string>> _running = running;

	private readonly Func<IReadOnlyList<string>> _commits = commits;

	private readonly Func<int> _saves = saves;

	private readonly Func<bool> _loggedOut = loggedOut;

	/// <summary>Gets the canned command outputs.</summary>
	public IDictionary<string, string[]> Outputs { get; } = outputs;

	/// <summary>Gets the configuration lines the device refuses, or <see langword="null"/> when the simulator cannot refuse lines.</summary>
	public ISet<string>? Rejected { get; } = rejected;

	/// <summary>Gets every configuration line the device accepted, active or not.</summary>
	public IReadOnlyList<string> Applied => _applied();

	/// <summary>Gets the configuration lines that are active: on a commit-model platform only what a commit activated.</summary>
	public IReadOnlyList<string> Running => _running();

	/// <summary>Gets the commit commands the device executed.</summary>
	public IReadOnlyList<string> Commits => _commits();

	/// <summary>Gets how many times the device saved its configuration.</summary>
	public int SaveCount => _saves();

	/// <summary>Gets whether the device saw a logout.</summary>
	public bool LoggedOut => _loggedOut();

	/// <summary>Creates the transport that plays this device.</summary>
	/// <param name="time">The fake clock the transcript runs on.</param>
	/// <returns>The transport, positioned at the login banner and prompt.</returns>
	public ScriptedDeviceTransport Attach(ManualTimeProvider time) => _attach(time);
}
