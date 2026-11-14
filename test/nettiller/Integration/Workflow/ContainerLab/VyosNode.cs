// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Integration.NetTiller.ContainerLab.Fixtures;

namespace GoldBull.Integration.NetTiller.ContainerLab;

/// <summary>
/// What a VyOS test needs from the lab's router: a NetTiller client of its own (a separate DI container, so two nodes of this class never share a session gate), the device target, and the
/// things only the node itself can do (<c>docker exec</c> as root: read <c>config.boot</c>, install a commit hook, make the file unwritable).
/// </summary>
internal sealed class VyosNode : IDisposable
{
	/// <summary>The directory of the commit hooks that run after a commit has been applied and before the CLI returns its prompt.</summary>
	public const string POST_HOOK_DIRECTORY = "/config/scripts/commit/post-hooks.d";

	/// <summary>The directory of the commit hooks that run before a commit is applied.</summary>
	public const string PRE_HOOK_DIRECTORY = "/config/scripts/commit/pre-hooks.d";

	/// <summary>The name of the hook script every test installs (and removes).</summary>
	public const string HOOK_NAME = "10-nt-it-sleep";

	/// <summary>The file the configuration is saved to.</summary>
	public const string CONFIG_BOOT = "/config/config.boot";

	private readonly ServiceProvider _provider;

	private VyosNode(DeployedContainerLab lab, NetTillerOptions options, ServiceProvider provider)
	{
		Lab = lab;
		Options = options;
		_provider = provider;
		Client = provider.GetRequiredService<INetTillerClient>();
		Target = new DeviceTarget(options.Host ?? throw new InvalidOperationException("The lab options of the VyOS node have no host."), options.Port, options.DeviceType, VyosLab.NODE);
	}

	/// <summary>Gets the deployed lab.</summary>
	public DeployedContainerLab Lab { get; }

	/// <summary>Gets the options of the client (a copy of the lab defaults, adjusted by the caller).</summary>
	public NetTillerOptions Options { get; }

	/// <summary>Gets the client.</summary>
	public INetTillerClient Client { get; }

	/// <summary>Gets the target of the router.</summary>
	public DeviceTarget Target { get; }

	/// <summary>Creates a node handle with a client of its own.</summary>
	/// <param name="lab">The deployed lab.</param>
	/// <param name="configure">Adjusts the options of the client (for example to leave the device type unset for autodetection).</param>
	/// <returns>The handle; dispose it when the test ends.</returns>
	public static VyosNode Create(DeployedContainerLab lab, Action<NetTillerOptions>? configure = null)
	{
		ArgumentNullException.ThrowIfNull(lab);

		NetTillerOptions options = LabOptions(lab);
		configure?.Invoke(options);

		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers(copy => NetTillerWorkerHost.CopyOptions(options, copy)).UseSshProtocol(ssh => NetTillerWorkerHost.CopySshOptions(LabSshSettings.For(options), ssh));
		return new VyosNode(lab, options, services.BuildServiceProvider());
	}

	/// <summary>
	/// The connection options of every VyOS client and worker domain of these tests: the lab defaults and a read timeout of 90 s. A VyOS command answers within a second or two; the longer timeout is headroom for a router
	/// that shares a busy Docker host with other labs.
	/// </summary>
	/// <param name="lab">The deployed lab.</param>
	/// <returns>The options.</returns>
	public static NetTillerOptions LabOptions(DeployedContainerLab lab)
	{
		NetTillerOptions options = ClabLabs.VyosDeviceOptions(lab, VyosLab.NODE);
		options.ReadTimeout = TimeSpan.FromSeconds(90);
		return options;
	}

	/// <summary>Reads <c>show configuration commands</c> (the set-format running configuration, nothing masked), as an operational command.</summary>
	/// <param name="cancellationToken">A token that abandons the call.</param>
	/// <returns>The text.</returns>
	public async Task<string> ReadRunningCommandsAsync(CancellationToken cancellationToken)
	{
		CommandResult result = await Client.SendCommandAsync(Target, "show configuration commands", null, cancellationToken).ConfigureAwait(false);
		return result.Output;
	}

	/// <summary>Commits (and optionally saves) configuration lines through a plain NetTiller send.</summary>
	/// <param name="lines">The lines.</param>
	/// <param name="save">Whether to save after the commit.</param>
	/// <param name="cancellationToken">A token that abandons the call.</param>
	/// <returns>The result.</returns>
	public Task<ConfigResult> CommitAsync(IReadOnlyList<string> lines, bool save, CancellationToken cancellationToken) =>
		Client.SendConfigAsync(Target, lines, new ConfigOptions { CommitAfter = true, SaveAfter = save }, cancellationToken);

	/// <summary>Puts the configuration back: commits the delete lines, best effort (a failure here must not hide the failure of the test that called it, so it is reported to the output only).</summary>
	/// <param name="save">Whether to save after the commit (a test that saved the configuration saves the restored one too).</param>
	/// <param name="deleteLines">The <c>delete</c> lines.</param>
	/// <returns>A task that completes when the attempt is over.</returns>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Restoring the lab runs in a finally block: whatever goes wrong there must not replace the failure of the test.")]
	public async Task RestoreAsync(bool save, params IReadOnlyList<string> deleteLines)
	{
		try
		{
			_ = await CommitAsync(deleteLines, save, CancellationToken.None).ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			TestContext.Current.SendDiagnosticMessage($"Restoring the VyOS configuration ({string.Join("; ", deleteLines)}) failed: {ex.GetType().Name}: {ex.Message}");
		}
	}

	/// <summary>Runs a shell script as root inside the router container.</summary>
	/// <param name="script">The script; it must not contain a double quote.</param>
	/// <param name="cancellationToken">A token that abandons the call.</param>
	/// <returns>The result; it fails the test when the script exits with a non-zero code.</returns>
	public async Task<ContainerLabExecResult> ShellAsync(string script, CancellationToken cancellationToken)
	{
		ContainerLabExecResult result = await Lab.ExecAsync(VyosLab.NODE, $"sh -c \"{script}\"", cancellationToken).ConfigureAwait(false);
		if (result.ExitCode != 0)
		{
			Assert.Fail($"`sh -c \"{script}\"` inside {VyosLab.NODE} exited with {result.ExitCode}: {result.Stdout}{result.Stderr}");
		}

		return result;
	}

	/// <summary>Reads <c>/config/config.boot</c>, the saved configuration.</summary>
	/// <param name="cancellationToken">A token that abandons the call.</param>
	/// <returns>The file's text.</returns>
	public async Task<string> ReadConfigBootAsync(CancellationToken cancellationToken) =>
		(await ShellAsync($"cat {CONFIG_BOOT}", cancellationToken).ConfigureAwait(false)).Stdout;

	/// <summary>Installs a commit hook that sleeps, in the pre-commit or the post-commit directory (<c>run-parts</c> runs it on every commit until <see cref="RemoveHookAsync"/>).</summary>
	/// <param name="directory"><see cref="PRE_HOOK_DIRECTORY"/> or <see cref="POST_HOOK_DIRECTORY"/>.</param>
	/// <param name="sleepSeconds">How long the hook sleeps.</param>
	/// <param name="cancellationToken">A token that abandons the call.</param>
	/// <returns>A task that completes when the hook is in place.</returns>
	public async Task InstallHookAsync(string directory, int sleepSeconds, CancellationToken cancellationToken)
	{
		string file = $"{directory}/{HOOK_NAME}";
		_ = await ShellAsync($"mkdir -p {directory} && echo '#!/bin/sh' > {file} && echo 'sleep {sleepSeconds}' >> {file} && chmod 755 {file}", cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Removes the hook of <see cref="InstallHookAsync"/> from both directories; harmless when it is not there.</summary>
	/// <returns>A task that completes when both are gone.</returns>
	public async Task RemoveHookAsync() =>
		_ = await ShellAsync($"rm -f {PRE_HOOK_DIRECTORY}/{HOOK_NAME} {POST_HOOK_DIRECTORY}/{HOOK_NAME}", CancellationToken.None).ConfigureAwait(false);

	/// <summary>Makes <c>config.boot</c> immutable (<c>chattr +i</c>) so that a save cannot replace it, or writable again.</summary>
	/// <param name="immutable"><see langword="true"/> to make the file immutable.</param>
	/// <param name="cancellationToken">A token that abandons the call.</param>
	/// <returns>A task that completes when the attribute is set.</returns>
	public async Task SetConfigBootImmutableAsync(bool immutable, CancellationToken cancellationToken) =>
		_ = await ShellAsync($"chattr {(immutable ? '+' : '-')}i {CONFIG_BOOT}", cancellationToken).ConfigureAwait(false);

	/// <inheritdoc/>
	public void Dispose() => _provider.Dispose();
}
