// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------


namespace GoldBull.ContainerLab;

/// <summary>
/// A handle to a deployed containerlab lab: inspects it, resolves reachable node endpoints, and tears it down.
/// </summary>
/// <remarks>
/// <para>
/// Returned by <see cref="ContainerLabEnvironment.DeployAsync"/>. A plain <see cref="IAsyncDisposable"/> rather than
/// a framework-specific test fixture type: a consuming test project wraps this in its own <c>IAsyncLifetime</c>
/// fixture, the same way this repository's existing NetTiller fixtures wrap a Berth <c>IContainer</c>,
/// instead of this library depending on a test framework itself.
/// </para>
/// <para>
/// Exposes <see cref="ExecAsync"/>, <see cref="SetNetemAsync"/>, and <see cref="ResetNetemAsync"/> against a
/// deployed node, each a thin wrapper over <see cref="Runner.ContainerLabArgumentBuilder.BuildExec"/>/
/// <c>BuildNetemSet</c>/<c>BuildNetemReset</c>, run through <see cref="ContainerLabEnvironment.WithContainerlabBinary"/>
/// exactly like every other command this type execs into the helper container.
/// </para>
/// </remarks>
/// <seealso cref="ContainerLabEnvironment"/>
public sealed class DeployedContainerLab : IAsyncDisposable
{
	private readonly Runner.ContainerLabHelperContainer _helper;
	private readonly string? _prefix;
	private readonly string _topologyPath;
	private readonly string _sharedWorkdirHostPath;
	private readonly IReadOnlyDictionary<(string NodeName, int ContainerPort), int> _portMap;
	private bool _disposed;

	internal DeployedContainerLab(
		Runner.ContainerLabHelperContainer helper,
		string resolvedLabName,
		string? prefix,
		string topologyPath,
		string sharedWorkdirHostPath,
		IReadOnlyDictionary<(string NodeName, int ContainerPort), int> portMap)
	{
		_helper = helper;
		ResolvedLabName = resolvedLabName;
		_prefix = prefix;
		_topologyPath = topologyPath;
		_sharedWorkdirHostPath = sharedWorkdirHostPath;
		_portMap = portMap;
	}

	/// <summary>Gets the resolved (suffixed) lab name containerlab actually deployed.</summary>
	/// <value>The caller's original lab name with the per-deploy-unique suffix <see cref="ContainerLabEnvironment"/> appended.</value>
	public string ResolvedLabName { get; }

	/// <summary>
	/// Re-runs <c>containerlab inspect</c> and returns the currently reported nodes.
	/// </summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the inspect result.</returns>
	/// <exception cref="ObjectDisposedException">Thrown when this instance has already been disposed.</exception>
	/// <exception cref="Exceptions.ContainerLabException">
	/// Thrown, coded <see cref="Exceptions.ContainerLabErrorCodes.COMMAND_FAILED"/>, when <c>containerlab inspect</c> exits with a non-zero
	/// status, or coded <see cref="Exceptions.ContainerLabErrorCodes.UNKNOWN"/> when its output matches neither candidate wire shape this
	/// library models (see <see cref="Inspect.ContainerLabInspectResult"/>).
	/// </exception>
	/// <remarks>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// </remarks>
	public async Task<Inspect.ContainerLabInspectResult> InspectAsync(CancellationToken cancellationToken = default)
	{
		ObjectDisposedException.ThrowIf(_disposed, this);

		ContainerLabCommandResult result = await _helper.ExecAsync(
			ContainerLabEnvironment.WithContainerlabBinary(Runner.ContainerLabArgumentBuilder.BuildInspect(_topologyPath)), cancellationToken).ConfigureAwait(false);
		if (result.ExitCode != 0)
		{
			throw Exceptions.ContainerLabException.Create(
				Exceptions.ContainerLabErrorCodes.COMMAND_FAILED,
				$"containerlab inspect exited with code {result.ExitCode}: {result.Stderr}");
		}

		return new Inspect.ContainerLabInspectResult { Nodes = ContainerLabEnvironment.ParseInspectNodes(result.Stdout) };
	}

	/// <summary>
	/// Resolves a reachable host/port pair for a published container port of a node.
	/// </summary>
	/// <param name="nodeName">The bare topology node name.</param>
	/// <param name="containerPort">The container port that was published in the node's topology entry.</param>
	/// <returns>The reachable host/port pair.</returns>
	/// <exception cref="ArgumentException">
	/// Thrown when <paramref name="nodeName"/> is <see langword="null"/>, empty, or whitespace, or when
	/// <paramref name="nodeName"/>/<paramref name="containerPort"/> was not a port entry of the deployed topology.
	/// </exception>
	/// <exception cref="ObjectDisposedException">Thrown when this instance has already been disposed.</exception>
	public ContainerLabNodeEndpoint GetNodeEndpoint(string nodeName, int containerPort)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(nodeName);
		ObjectDisposedException.ThrowIf(_disposed, this);

		if (!_portMap.TryGetValue((nodeName, containerPort), out int hostPort))
		{
			throw new ArgumentException(
				$"Node '{nodeName}' has no published port entry for container port {containerPort}.", nameof(containerPort));
		}

		return new ContainerLabNodeEndpoint { Host = _helper.Hostname, Port = hostPort };
	}

	/// <summary>
	/// Applies link-impairment settings to a node interface via <c>containerlab tools netem set</c>.
	/// </summary>
	/// <param name="nodeName">The bare topology node name.</param>
	/// <param name="interfaceName">The node interface to impair (for example <c>eth1</c>).</param>
	/// <param name="options">The impairment settings to apply.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="nodeName"/> or <paramref name="interfaceName"/> is <see langword="null"/>, empty, or whitespace.</exception>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="options"/> is <see langword="null"/>.</exception>
	/// <exception cref="ObjectDisposedException">Thrown when this instance has already been disposed.</exception>
	/// <exception cref="Exceptions.ContainerLabException">
	/// Thrown, coded <see cref="Exceptions.ContainerLabErrorCodes.COMMAND_FAILED"/>, when <c>containerlab tools netem set</c> exits with a non-zero status.
	/// </exception>
	/// <remarks>
	/// <para>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// </para>
	/// <para>
	/// Built through <see cref="Runner.ContainerLabArgumentBuilder.BuildNetemSet"/>, which resolves <paramref name="nodeName"/> into the <c>-n</c> node
	/// reference via <see cref="Runner.ContainerLabArgumentBuilder.ResolveNetemNodeRef"/> — CONFIRMED against the real pinned image (captured twice,
	/// identical result both times) to require the full <c>&lt;prefix&gt;-&lt;lab&gt;-&lt;node&gt;</c> container name, not the bare topology node name.
	/// The topology's own resolved <c>Prefix</c>, tracked alongside the resolved lab name, is threaded through so a topology with a custom, non-default
	/// prefix still resolves the correct container reference.
	/// </para>
	/// <para>
	/// Applying the impairment can still report success (exit <c>0</c>) on a host whose kernel cannot load the <c>sch_netem</c> module — observed directly
	/// on this development box's Docker setup (Rancher Desktop/WSL2) — in which case containerlab logs a <c>WARN failed to load sch_netem kernel module</c>
	/// but still prints the impairment table and exits <c>0</c>; whether the impairment actually takes effect at the kernel level in that case is not
	/// confirmed by this library.
	/// </para>
	/// </remarks>
	/// <seealso cref="ResetNetemAsync"/>
	/// <seealso cref="Netem.ContainerLabNetemOptions"/>
	public async Task SetNetemAsync(string nodeName, string interfaceName, Netem.ContainerLabNetemOptions options, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(nodeName);
		ArgumentException.ThrowIfNullOrWhiteSpace(interfaceName);
		ArgumentNullException.ThrowIfNull(options);
		ObjectDisposedException.ThrowIf(_disposed, this);

		ContainerLabCommandResult result = await _helper.ExecAsync(
			ContainerLabEnvironment.WithContainerlabBinary(Runner.ContainerLabArgumentBuilder.BuildNetemSet(
				_prefix, ResolvedLabName, nodeName, interfaceName, options.Delay, options.Jitter, options.Loss, options.Rate, options.Corruption)),
			cancellationToken).ConfigureAwait(false);
		if (result.ExitCode != 0)
		{
			throw Exceptions.ContainerLabException.Create(
				Exceptions.ContainerLabErrorCodes.COMMAND_FAILED,
				$"containerlab tools netem set exited with code {result.ExitCode}: {result.Stderr}");
		}
	}

	/// <summary>
	/// Clears link-impairment settings from a node interface via <c>containerlab tools netem reset</c>.
	/// </summary>
	/// <param name="nodeName">The bare topology node name.</param>
	/// <param name="interfaceName">The node interface to reset.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="nodeName"/> or <paramref name="interfaceName"/> is <see langword="null"/>, empty, or whitespace.</exception>
	/// <exception cref="ObjectDisposedException">Thrown when this instance has already been disposed.</exception>
	/// <exception cref="Exceptions.ContainerLabException">
	/// Thrown, coded <see cref="Exceptions.ContainerLabErrorCodes.COMMAND_FAILED"/>, when <c>containerlab tools netem reset</c> exits with a non-zero status.
	/// </exception>
	/// <remarks>
	/// <para>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// </para>
	/// </remarks>
	/// <seealso cref="SetNetemAsync"/>
	public async Task ResetNetemAsync(string nodeName, string interfaceName, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(nodeName);
		ArgumentException.ThrowIfNullOrWhiteSpace(interfaceName);
		ObjectDisposedException.ThrowIf(_disposed, this);

		ContainerLabCommandResult result = await _helper.ExecAsync(
			ContainerLabEnvironment.WithContainerlabBinary(Runner.ContainerLabArgumentBuilder.BuildNetemReset(_prefix, ResolvedLabName, nodeName, interfaceName)),
			cancellationToken).ConfigureAwait(false);
		if (result.ExitCode != 0)
		{
			throw Exceptions.ContainerLabException.Create(
				Exceptions.ContainerLabErrorCodes.COMMAND_FAILED,
				$"containerlab tools netem reset exited with code {result.ExitCode}: {result.Stderr}");
		}
	}

	/// <summary>
	/// Runs a command inside a deployed node via <c>containerlab exec</c>.
	/// </summary>
	/// <param name="nodeName">The bare topology node name to target.</param>
	/// <param name="command">The command to run inside the node. CONFIRMED against the real pinned image: containerlab splits this string into argv
	/// elements itself and runs it directly, with no shell involved — pipes, <c>&amp;&amp;</c>, redirects, and quoted arguments containing spaces do not
	/// behave as a caller used to shell semantics might expect; wrap the command in <c>sh -c "..."</c> explicitly if shell behavior is needed.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the target command's own result.</returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="nodeName"/> or <paramref name="command"/> is <see langword="null"/>, empty, or whitespace.</exception>
	/// <exception cref="ObjectDisposedException">Thrown when this instance has already been disposed.</exception>
	/// <exception cref="Exceptions.ContainerLabException">
	/// Thrown, coded <see cref="Exceptions.ContainerLabErrorCodes.COMMAND_FAILED"/>, when the <c>containerlab exec</c> process itself exits with a non-zero
	/// status — confirmed to mean the exec mechanism itself failed (for example the node could not be found), not that the target command failed; or coded
	/// <see cref="Exceptions.ContainerLabErrorCodes.UNKNOWN"/> when its output does not match the one confirmed success shape this library models (see
	/// <see cref="Exec.ContainerLabExecResultParser"/>).
	/// </exception>
	/// <remarks>
	/// <para>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// </para>
	/// <para>
	/// Built through <see cref="Runner.ContainerLabArgumentBuilder.BuildExec"/>, scoped to this lab's own topology file (<c>-t</c>) rather than relying on
	/// <c>--label</c> alone — required, not optional, because omitting <c>-t</c> would let <c>clab-node-name=&lt;node&gt;</c> match a same-named node in
	/// every other lab running on the same host, not just this one.
	/// </para>
	/// <para>
	/// <b>Does not throw on the target command's own non-zero exit code.</b> CONFIRMED against the real pinned image (captured twice, identical result both
	/// times): <c>containerlab exec</c>'s own process exit code reflects only whether the exec mechanism itself succeeded (node found, topology parsed) —
	/// it stayed <c>0</c> for <c>ls /nonexistent</c> even though that command's own <c>return-code</c> inside the JSON envelope was <c>1</c>. This method
	/// therefore throws only when the outer process itself fails (see the <c>COMMAND_FAILED</c>/<c>Unknown</c> exceptions above); a non-zero
	/// <see cref="Exec.ContainerLabExecResult.ExitCode"/> on the returned result is the target command's own, unexceptional failure, surfaced for a caller
	/// that deliberately runs a command expected to fail (for example a diagnostic probe) to inspect — unlike <see cref="InspectAsync"/>,
	/// <see cref="SetNetemAsync"/>, and <see cref="ResetNetemAsync"/>, where a non-zero exit always means this library's own command failed.
	/// </para>
	/// </remarks>
	/// <seealso cref="Exec.ContainerLabExecResult"/>
	/// <seealso cref="Exec.ContainerLabExecResultParser"/>
	public async Task<Exec.ContainerLabExecResult> ExecAsync(string nodeName, string command, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(nodeName);
		ArgumentException.ThrowIfNullOrWhiteSpace(command);
		ObjectDisposedException.ThrowIf(_disposed, this);

		ContainerLabCommandResult result = await _helper.ExecAsync(
			ContainerLabEnvironment.WithContainerlabBinary(Runner.ContainerLabArgumentBuilder.BuildExec(_topologyPath, nodeName, command)),
			cancellationToken).ConfigureAwait(false);
		if (result.ExitCode != 0)
		{
			throw Exceptions.ContainerLabException.Create(
				Exceptions.ContainerLabErrorCodes.COMMAND_FAILED,
				$"containerlab exec exited with code {result.ExitCode}: {result.Stdout} {result.Stderr}");
		}

		return Exec.ContainerLabExecResultParser.Parse(result.Stdout);
	}

	/// <summary>
	/// Tears down the deployed lab and disposes the helper container.
	/// </summary>
	/// <returns>A <see cref="ValueTask"/> representing the asynchronous operation.</returns>
	/// <remarks>
	/// <para>
	/// Idempotent: calling this more than once after the first call has no further effect. Runs <code>containerlab
	/// destroy --cleanup</code> with a small bounded retry (the early Docker spike found this step failing
	/// intermittently on at least one real Docker setup), removes the shared workdir, then disposes the helper
	/// container; <see cref="ContainerLabOrphanSweeper"/> is the backstop if any of this fails.
	/// </para>
	/// </remarks>
	public async ValueTask DisposeAsync()
	{
		if (_disposed)
		{
			return;
		}

		_disposed = true;

		await ContainerLabEnvironment.DestroyBestEffortAsync(_helper, _topologyPath, CancellationToken.None).ConfigureAwait(false);
		try
		{
			await _helper.ExecAsync(["rm", "-rf", _sharedWorkdirHostPath], CancellationToken.None).ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is not OperationCanceledException)
		{
			// Best-effort: a leaked workdir is a known, accepted risk. ContainerLabOrphanSweeper deliberately does
			// not cover this directory either (see its own remarks) — only containers and networks.
		}

		await _helper.DisposeAsync().ConfigureAwait(false);
	}
}
