// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.Fixtures;

/// <summary>
/// One registered SSH device type together with the transcript simulator that plays it and the expectations its tests use.
/// </summary>
internal sealed record DeviceScenario
{
	/// <summary>Gets the registered device type.</summary>
	public required string DeviceType { get; init; }

	/// <summary>Gets the factory of the simulated device; called once per SSH shell.</summary>
	public required Func<ScriptedDevice> Create { get; init; }

	/// <summary>Gets a harmless command whose canned output the simulator knows.</summary>
	public required string ShowCommand { get; init; }

	/// <summary>Gets text that must appear in the output of <see cref="ShowCommand"/>.</summary>
	public required string ShowExpected { get; init; }

	/// <summary>Gets whether the simulator starts unprivileged and elevates with <see cref="ScriptedCredentials.SECRET"/> (enable mode, or <c>sudo -s</c>).</summary>
	public bool HasEnable { get; init; }

	/// <summary>Gets the last character of the prompt before enabling.</summary>
	public string PromptBeforeEnable { get; init; } = ">";

	/// <summary>Gets the last character of the prompt after enabling.</summary>
	public string PromptAfterEnable { get; init; } = "#";

	/// <summary>Gets the configuration-mode expectations; <see langword="null"/> when the platform has no configuration mode.</summary>
	public ConfigCase? Config { get; init; }

	/// <summary>Gets the configuration-snapshot expectations; <see langword="null"/> when the platform cannot print its configuration.</summary>
	public RedactionCase? Redaction { get; init; }

	/// <summary>Gets how much simulated time the server lets the simulator run after each line.</summary>
	public TimeSpan DelayedOutputWindow { get; init; } = TimeSpan.FromSeconds(2);

	/// <summary>Gets whether the platform reads login options after a plus sign in the login name (RouterOS), so the server of the scenario accepts the account named before it.</summary>
	public bool AcceptsLoginOptions { get; init; }

	/// <summary>Gets a value that is <see langword="true"/> for the scenarios that own a simulator, <see langword="false"/> for an alias of another device type.</summary>
	public bool IsPrimary { get; init; } = true;

	/// <summary>Gets the enable secret (or <c>sudo</c> password) a client must configure, or <see langword="null"/> when the scenario has no enable mode.</summary>
	public string? PrivilegedModeSecret => HasEnable ? ScriptedCredentials.SECRET : null;

	/// <summary>Creates a server that plays this scenario.</summary>
	/// <param name="options">The server options; <see langword="null"/> for the defaults of the scenario.</param>
	/// <param name="customize">A hook that changes each simulated device before it serves its shell (for example to add a refused line); <see langword="null"/> for none.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the running server.</returns>
	public Task<ScriptedSshServer> StartServerAsync(ScriptedServerOptions? options = null, Action<ScriptedDevice>? customize = null, CancellationToken cancellationToken = default)
	{
		Func<ScriptedDevice> create = Create;
		return ScriptedSshServer.StartAsync(
			customize is null
				? create
				: () =>
				{
					ScriptedDevice device = create();
					customize(device);
					return device;
				},
			(options ?? new ScriptedServerOptions()) with { DelayedOutputWindow = DelayedOutputWindow, AcceptsLoginOptions = AcceptsLoginOptions || options?.AcceptsLoginOptions == true },
			cancellationToken);
	}

	/// <inheritdoc/>
	public override string ToString() => DeviceType;
}
