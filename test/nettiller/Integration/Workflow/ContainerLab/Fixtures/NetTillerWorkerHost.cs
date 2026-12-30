// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Configuration;

namespace GoldBull.Integration.NetTiller.ContainerLab.Fixtures;

/// <summary>
/// The workflow stack of this tier, in one process: a worker that registers the real <c>NetTiller.Workflow</c> workflows and the real <c>NetTiller.Workflow.Steps</c> steps for one or more
/// credential domains over the shared PostgreSQL database, and a client.
/// </summary>
/// <remarks>
/// <para>
/// A thin layer over <see cref="WorkflowIntegrationHost"/> that gives the lab tests the shape they need: domains described by full Core options (<see cref="NetTillerDomain"/>) rather than by a
/// user name and a password, test-only workflows, a <c>linux</c> running-configuration command, workflows and history trees read by instance id, and a secrecy scan that looks at every child workflow too.
/// Start it with <see cref="StartAsync(NetTillerOptions, CancellationToken)"/> for the common single-device case or with
/// <see cref="StartAsync(IReadOnlyList{NetTillerDomain}, IReadOnlyList{Type}?, string?, CancellationToken)"/> for several credential domains (a mixed-vendor lab), test-only workflows (a parent
/// that schedules the real ones by name) and a <c>linux</c> running-configuration command. Start a workflow with <see cref="StartWorkflowAsync{TInput}"/>, finish it with
/// <see cref="WaitAsync{TResult}"/> (or both with <see cref="RunAsync{TInput, TResult}"/>), and watch it meanwhile with <see cref="GetHistoryAsync"/>, <see cref="WaitForHistoryAsync"/>,
/// <see cref="GetTreeAsync"/> and <see cref="WaitForTreeAsync"/>; <see cref="RaiseEventAsync"/> delivers an external event to a waiting workflow.
/// </para>
/// <para>
/// Every finished run is scanned: neither the history, the input, the output nor the status of the run and of every child workflow it created may contain a configured credential of ANY domain
/// (see <see cref="Secrets"/>); a leak fails the test. Every wait is a bounded poll that ends as soon as its condition holds.
/// </para>
/// <para>
/// The step timeout is <see cref="StepTimeout"/> (three minutes): it must stay above the 120 s commit read timeout of the config steps, or a cut-off commit would end as
/// <c>CommitOutcomeUnknown</c> instead of its real result. <see cref="WorkflowDeadline"/> (five minutes) is above it, so a cut-off step surfaces as a Failed workflow, not as the host's own timeout.
/// The workflow store renews the lease of a work item while its step or turn runs, so the host needs no raised lease for a real device session that lasts minutes.
/// </para>
/// <para>
/// The database is the shared <see cref="NetTillerPostgreSqlFixture"/> of the assembly: the host asks for it when it starts, so a test that starts a host is skipped when no Docker engine answers and
/// failed when an engine answers but the container cannot be used.
/// </para>
/// </remarks>
internal sealed class NetTillerWorkerHost : IAsyncDisposable
{
	/// <summary>The step timeout every domain is registered with: above the 120 s commit read timeout of the config steps.</summary>
	public static readonly TimeSpan StepTimeout = TimeSpan.FromSeconds(180);

	/// <summary>The longest a test waits for a workflow to finish by default; above <see cref="StepTimeout"/>.</summary>
	public static readonly TimeSpan WorkflowDeadline = TimeSpan.FromSeconds(300);

	private readonly WorkflowIntegrationHost _host;

	private readonly IReadOnlyList<NetTillerDomain> _domains;

	private NetTillerWorkerHost(WorkflowIntegrationHost host, IReadOnlyList<NetTillerDomain> domains, RefusedLoginCounter logins)
	{
		_host = host;
		_domains = domains;
		Logins = logins;
	}

	/// <summary>Gets the count of the logins the worker's sessions made and the router refused; it stays at zero unless a domain sets <see cref="NetTillerDomain.RetriesRefusedLogins"/>.</summary>
	public RefusedLoginCounter Logins { get; }

	/// <summary>Gets the host this one is a layer over, for a test that needs the store or the client themselves (for example to list every execution of an instance).</summary>
	public WorkflowIntegrationHost Inner => _host;

	/// <summary>Gets the workflow client.</summary>
	public IWorkflowClient Client => _host.Client;

	/// <summary>Gets every credential the host's secrecy scan looks for: the secrets of all domains (see <see cref="NetTillerDomain.Secrets"/>) and the private-key marker.</summary>
	public IReadOnlyList<string> Secrets => [.. _domains.SelectMany(static domain => domain.Secrets).Distinct(StringComparer.Ordinal), ClabSecretScan.PRIVATE_KEY_MARKER];

	/// <summary>Gets the ids of every workflow started through this host, in start order.</summary>
	public IReadOnlyList<string> InstanceIds => _host.InstanceIds;

	/// <summary>Gets the configuration normalizer of the worker's container: the one that makes the hashes of the snapshots the worker takes, with the rules of every driver the worker added.</summary>
	/// <value>The normalizer. One made with its public constructor knows the built-in platforms only, so a test that asks what the worker removes from a configuration reads it here.</value>
	/// <exception cref="InvalidOperationException">The worker is not running.</exception>
	public ConfigNormalizer Normalizer => _host.WorkerServices.GetRequiredService<ConfigNormalizer>();

	/// <summary>Gets the service provider of the worker: the container its sessions are built from.</summary>
	/// <value>The provider of the running worker.</value>
	/// <exception cref="InvalidOperationException">The worker is not running.</exception>
	public IServiceProvider WorkerServices => _host.WorkerServices;

	/// <summary>Builds and starts a host with one default (key-less) credential domain: client and a worker configured for one real device connection.</summary>
	/// <param name="deviceOptions">The Core options of the single credential domain the worker's steps connect with. Every property of them is used, and so are the SSH settings kept for them (see <see cref="LabSshSettings"/>).</param>
	/// <param name="cancellationToken">A token that abandons the start.</param>
	/// <returns>The running host; the caller disposes it.</returns>
	public static Task<NetTillerWorkerHost> StartAsync(NetTillerOptions deviceOptions, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(deviceOptions);

		return StartAsync([NetTillerDomain.Default(deviceOptions)], extraWorkflows: null, linuxRunningConfigCommand: null, cancellationToken);
	}

	/// <summary>Builds and starts a host with any number of credential domains, test-only workflows and a <c>linux</c> running-configuration command.</summary>
	/// <param name="domains">The credential domains: at most one without a key, keys unique (case-sensitive). The host copies every property of their Core options (see <see cref="CopyOptions"/>).</param>
	/// <param name="extraWorkflows">Test-only workflow types (classes annotated with <c>[Workflow]</c>) registered next to the real NetTiller ones, for example a parent that schedules the real workflows by name; <see langword="null"/> for none.</param>
	/// <param name="linuxRunningConfigCommand">The command the <c>linux</c> driver runs to read the configuration (the driver has no built-in one), shared by every domain; <see langword="null"/> leaves the driver without one.</param>
	/// <param name="cancellationToken">A token that abandons the start.</param>
	/// <returns>The running host; the caller disposes it.</returns>
	/// <exception cref="ArgumentException">There is no domain, two domains share a key, or more than one has none.</exception>
	public static Task<NetTillerWorkerHost> StartAsync(
		IReadOnlyList<NetTillerDomain> domains,
		IReadOnlyList<Type>? extraWorkflows = null,
		string? linuxRunningConfigCommand = null,
		CancellationToken cancellationToken = default) =>
		StartCoreAsync(domains, extraWorkflows, linuxRunningConfigCommand, configureServices: null, cancellationToken);

	/// <summary>Builds and starts a host with any number of credential domains and a hook that changes the service collection of the worker, for a test that registers the governance of the worker.</summary>
	/// <param name="domains">The credential domains: at most one without a key, keys unique (case-sensitive).</param>
	/// <param name="configureServices">A hook that changes the service collection of the worker after the NetTiller services of every domain are registered.</param>
	/// <param name="cancellationToken">A token that abandons the start.</param>
	/// <returns>The running host; the caller disposes it.</returns>
	/// <exception cref="ArgumentException">There is no domain, two domains share a key, or more than one has none.</exception>
	public static Task<NetTillerWorkerHost> StartAsync(IReadOnlyList<NetTillerDomain> domains, Action<IServiceCollection> configureServices, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(configureServices);

		return StartCoreAsync(domains, extraWorkflows: null, linuxRunningConfigCommand: null, configureServices, cancellationToken);
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The started host is owned by the returned NetTillerWorkerHost, which disposes it.")]
	private static async Task<NetTillerWorkerHost> StartCoreAsync(
		IReadOnlyList<NetTillerDomain> domains,
		IReadOnlyList<Type>? extraWorkflows,
		string? linuxRunningConfigCommand,
		Action<IServiceCollection>? configureServices,
		CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(domains);
		ValidateDomains(domains);

		NetTillerDomain[] copy = [.. domains];
		RefusedLoginCounter logins = new();
		WorkflowHostOptions options = new()
		{
			ConfigureServices = services =>
			{
				if (copy.Any(static domain => domain.RetriesRefusedLogins))
				{
					_ = services.AddRefusedLoginRetry(logins);
				}

				configureServices?.Invoke(services);
			},
			Domains = [.. copy.Select(static domain => new WorkflowDomain(domain.Key, domain.Core.Username ?? string.Empty, domain.Core.Password ?? string.Empty, domain.Core.PrivilegedModeSecret, string.Empty) { ScannedSecrets = domain.Secrets })],
			LinuxRunningConfigCommand = linuxRunningConfigCommand,
			ExtraWorkflows = extraWorkflows ?? [],
			PrivateKeyMarkers = [ClabSecretScan.PRIVATE_KEY_MARKER],
			StepTimeout = StepTimeout,
			RunDeadline = WorkflowDeadline,
			ConfigureCore = (key, core) => CopyOptions(Domain(copy, key).Core, core),
			ConfigureSsh = (key, ssh) => CopySshOptions(LabSshSettings.For(Domain(copy, key).Core), ssh),
			ConfigureSshDomain = (key, netTiller) => netTiller.AddRouterOsAlgorithms(Domain(copy, key).Core.DeviceType),
			ConfigureSteps = (key, step) => step.AllowRequestConnectionOverride = Domain(copy, key).AllowRequestConnectionOverride,
		};

		NetTillerPostgreSqlFixture postgres = await TestContext.Current.GetFixture<NetTillerPostgreSqlFixture>()
			?? throw new InvalidOperationException("The PostgreSQL assembly fixture is not registered.");
		WorkflowIntegrationHost host = await postgres.StartHostAsync(options, cancellationToken).ConfigureAwait(false);
		return new NetTillerWorkerHost(host, copy, logins);
	}

	/// <summary>
	/// Copies every property of one set of Core options onto another: the scalars one by one and the patterns of <see cref="NetTillerOptions.SecretLinePatterns"/> as a new list and the entries of <see cref="NetTillerOptions.EnterSequences"/> as a new map. The copy is typed, a line per
	/// property: the field-by-field copy it replaced silently dropped <c>DeviceType</c>, <c>PrivateKey</c> and <c>MaxConcurrentSessionsPerDevice</c>, and the reflection copy after it was a reflection use in a
	/// fixture of a library that is built to be AOT-clean. A property added to <see cref="NetTillerOptions"/> later is not copied until a line for it is added here; <c>NetTillerWorkerHostTests</c> fails until it is.
	/// The SSH settings are copied by <see cref="CopySshOptions"/>.
	/// </summary>
	/// <param name="source">The options to copy from.</param>
	/// <param name="target">The options to copy onto (typically the instance the host hands to its configure hook).</param>
	public static void CopyOptions(NetTillerOptions source, NetTillerOptions target)
	{
		ArgumentNullException.ThrowIfNull(source);
		ArgumentNullException.ThrowIfNull(target);

		target.Host = source.Host;
		target.Port = source.Port;
		target.DeviceType = source.DeviceType;
		target.EnterSequence = source.EnterSequence;
		target.Username = source.Username;
		target.Password = source.Password;
		target.PrivilegedModeSecret = source.PrivilegedModeSecret;
		target.PrivateKey = source.PrivateKey;
		target.PrivateKeyPath = source.PrivateKeyPath;
		target.PrivateKeyPassphrase = source.PrivateKeyPassphrase;
		target.ConnectionTimeout = source.ConnectionTimeout;
		target.ReadTimeout = source.ReadTimeout;
		target.ConfigReadTimeout = source.ConfigReadTimeout;
		target.MaxBufferedOutputLength = source.MaxBufferedOutputLength;
		target.MaxConcurrentSessionsPerDevice = source.MaxConcurrentSessionsPerDevice;
		target.SessionAcquireTimeout = source.SessionAcquireTimeout;
		target.SessionCloseTimeout = source.SessionCloseTimeout;
		target.ApprovalTimeout = source.ApprovalTimeout;
		target.GovernanceCallTimeout = source.GovernanceCallTimeout;
		target.AuditFailureMode = source.AuditFailureMode;
		target.FileTransferRoot = source.FileTransferRoot;
		target.FileTransferTimeout = source.FileTransferTimeout;
		target.FileTransferStartTimeout = source.FileTransferStartTimeout;
		target.RedactConfigSecrets = source.RedactConfigSecrets;
		target.RedactCommandOutput = source.RedactCommandOutput;
		target.SessionLogDirectory = source.SessionLogDirectory;
		target.SessionPoolEnabled = source.SessionPoolEnabled;
		target.SessionPoolMaxIdleSessions = source.SessionPoolMaxIdleSessions;
		target.SessionPoolIdleTimeout = source.SessionPoolIdleTimeout;
		target.SessionPoolMaxLifetime = source.SessionPoolMaxLifetime;
		target.SecretLinePatterns.Clear();
		target.SecretLinePatterns.AddRange(source.SecretLinePatterns);
		target.EnterSequences.Clear();
		foreach (KeyValuePair<string, string> sequence in source.EnterSequences)
		{
			target.EnterSequences[sequence.Key] = sequence.Value;
		}
	}

	/// <summary>
	/// Copies every property of one set of SSH options onto another: the scalars one by one, the pins of <see cref="SshOptions.HostKeyFingerprints"/> as new entries and a deep copy of
	/// <see cref="SshOptions.JumpHost"/>. The copy is typed for the reason given at <see cref="CopyOptions"/>; <c>NetTillerWorkerHostTests</c> fails until a property added later is copied here.
	/// </summary>
	/// <param name="source">The options to copy from.</param>
	/// <param name="target">The options to copy onto (typically the instance the host hands to its SSH configure hook).</param>
	public static void CopySshOptions(SshOptions source, SshOptions target)
	{
		ArgumentNullException.ThrowIfNull(source);
		ArgumentNullException.ThrowIfNull(target);

		target.HostKeyVerification = source.HostKeyVerification;
		target.DefaultPort = source.DefaultPort;
		target.KeepAliveInterval = source.KeepAliveInterval;
		target.AllowKeyboardInteractive = source.AllowKeyboardInteractive;
		target.MaxConcurrentChannels = source.MaxConcurrentChannels;
		target.ConfigureConnectionIdentity = source.ConfigureConnectionIdentity;
		target.HostKeyFingerprints.Clear();
		foreach (KeyValuePair<string, string> pin in source.HostKeyFingerprints)
		{
			target.HostKeyFingerprints[pin.Key] = pin.Value;
		}

		target.JumpHost = source.JumpHost is { } jumpHost
			? new SshJumpHostOptions
			{
				Host = jumpHost.Host,
				Port = jumpHost.Port,
				Username = jumpHost.Username,
				Password = jumpHost.Password,
				PrivateKey = jumpHost.PrivateKey,
				PrivateKeyPath = jumpHost.PrivateKeyPath,
				PrivateKeyPassphrase = jumpHost.PrivateKeyPassphrase,
			}
			: null;
	}

	/// <summary>Starts a workflow without waiting for it.</summary>
	/// <typeparam name="TInput">The input type.</typeparam>
	/// <param name="name">The workflow name.</param>
	/// <param name="version">The workflow version.</param>
	/// <param name="input">The input.</param>
	/// <param name="instanceId">The instance id; <see langword="null"/> for a fresh unique one.</param>
	/// <returns>The instance; pass it to <see cref="WaitAsync{TResult}"/>.</returns>
	public Task<WorkflowInstanceId> StartWorkflowAsync<TInput>(string name, string version, TInput input, string? instanceId = null) =>
		_host.StartWorkflowAsync(name, version, input, instanceId);

	/// <summary>
	/// Waits until a workflow has finished (completed, failed, terminated or canceled), then checks that nothing it left behind (its own and its children's history, input, output and status)
	/// holds a credential of any domain.
	/// </summary>
	/// <typeparam name="TResult">The result type.</typeparam>
	/// <param name="instance">The instance returned by <see cref="StartWorkflowAsync{TInput}"/>.</param>
	/// <param name="deadline">The longest wait; <see langword="null"/> for <see cref="WorkflowDeadline"/>.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>The finished run's state and deserialized result (<see langword="default"/> unless it completed with output).</returns>
	/// <exception cref="TimeoutException">The workflow did not finish within the deadline.</exception>
	public async Task<(WorkflowSnapshot State, TResult? Result)> WaitAsync<TResult>(WorkflowInstanceId instance, TimeSpan? deadline = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(instance);

		WorkflowRun<TResult> run = await _host.WaitAsync<TResult>(instance, deadline ?? WorkflowDeadline, cancellationToken).ConfigureAwait(false);

		// The invariant of every run of this tier: whatever the workflow (and every child it created) left behind holds no credential of the worker.
		IReadOnlyList<string> secrets = Secrets;
		foreach ((WorkflowSnapshot node, WorkflowHistory history) in await GetTreeAsync(instance.InstanceId, cancellationToken).ConfigureAwait(false))
		{
			string id = node.Instance.InstanceId;
			ClabSecretScan.AssertClean($"the history of {id}", history.Json, secrets);
			ClabSecretScan.AssertClean($"the input of {id}", node.Input, secrets);
			ClabSecretScan.AssertClean($"the output of {id}", node.Output, secrets);
			ClabSecretScan.AssertClean($"the status of {id}", node.CustomStatus, secrets);
		}

		return (run.Snapshot, run.Result);
	}

	/// <summary>Starts a workflow and waits for it to finish.</summary>
	/// <typeparam name="TInput">The input type.</typeparam>
	/// <typeparam name="TResult">The result type.</typeparam>
	/// <param name="name">The workflow name.</param>
	/// <param name="version">The workflow version.</param>
	/// <param name="input">The input.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>The finished run's state and deserialized result.</returns>
	/// <exception cref="TimeoutException">The workflow did not finish within <see cref="WorkflowDeadline"/>.</exception>
	public async Task<(WorkflowSnapshot State, TResult? Result)> RunAsync<TInput, TResult>(string name, string version, TInput input, CancellationToken cancellationToken = default)
	{
		WorkflowInstanceId instance = await StartWorkflowAsync(name, version, input).ConfigureAwait(false);
		return await WaitAsync<TResult>(instance, WorkflowDeadline, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Reads the latest state of an instance.</summary>
	/// <param name="instanceId">The instance id.</param>
	/// <returns>The state, or <see langword="null"/> when the instance does not exist yet.</returns>
	public Task<WorkflowSnapshot?> GetStateAsync(string instanceId)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);

		return _host.GetStateAsync(instanceId);
	}

	/// <summary>Reads and parses the history of the latest execution of an instance.</summary>
	/// <param name="instanceId">The instance id.</param>
	/// <returns>The parsed history, or <see langword="null"/> when the instance does not exist yet.</returns>
	public Task<WorkflowHistory?> GetHistoryAsync(string instanceId) => _host.GetHistoryAsync(instanceId);

	/// <summary>Reads the history of a workflow and, recursively, of every child workflow it created.</summary>
	/// <param name="instanceId">The id of the root instance.</param>
	/// <param name="cancellationToken">A token that abandons the reads.</param>
	/// <returns>One entry per instance of the tree, the root first: the state and the parsed history. Children that do not exist yet are left out.</returns>
	public Task<IReadOnlyList<(WorkflowSnapshot State, WorkflowHistory History)>> GetTreeAsync(string instanceId, CancellationToken cancellationToken = default) =>
		_host.GetTreeAsync(instanceId, cancellationToken);

	/// <summary>Polls the history of one instance until a condition on it holds (for example "the first status batch has completed").</summary>
	/// <param name="instanceId">The instance id.</param>
	/// <param name="condition">The condition on the parsed history.</param>
	/// <param name="deadline">The longest wait.</param>
	/// <param name="what">What is waited for, for the failure message.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>The history that satisfied the condition.</returns>
	/// <exception cref="TimeoutException">The condition did not hold within the deadline.</exception>
	public async Task<WorkflowHistory> WaitForHistoryAsync(string instanceId, Func<WorkflowHistory, bool> condition, TimeSpan deadline, string what, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);
		ArgumentNullException.ThrowIfNull(condition);

		WorkflowHistory? history = await PollAsync(
			() => GetHistoryAsync(instanceId),
			candidate => candidate is not null && condition(candidate),
			deadline,
			what,
			cancellationToken).ConfigureAwait(false);
		return history!;
	}

	/// <summary>Polls the history tree of an instance (the instance and its children) until a condition on it holds, for example "the shutdown push child has completed".</summary>
	/// <param name="instanceId">The id of the root instance.</param>
	/// <param name="condition">The condition on the tree (see <see cref="GetTreeAsync"/>).</param>
	/// <param name="deadline">The longest wait.</param>
	/// <param name="what">What is waited for, for the failure message.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>The tree that satisfied the condition.</returns>
	/// <exception cref="TimeoutException">The condition did not hold within the deadline.</exception>
	public Task<IReadOnlyList<(WorkflowSnapshot State, WorkflowHistory History)>> WaitForTreeAsync(
		string instanceId,
		Func<IReadOnlyList<(WorkflowSnapshot State, WorkflowHistory History)>, bool> condition,
		TimeSpan deadline,
		string what,
		CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);
		ArgumentNullException.ThrowIfNull(condition);

		return PollAsync(() => GetTreeAsync(instanceId, cancellationToken), condition, deadline, what, cancellationToken);
	}

	/// <summary>Delivers an external event to a workflow that waits for it (a test-only parent's <c>ReceiveEvent</c>).</summary>
	/// <param name="instanceId">The id of the workflow instance.</param>
	/// <param name="eventName">The event name the workflow waits for.</param>
	/// <param name="eventData">The event payload (it is serialized like a workflow input).</param>
	/// <param name="cancellationToken">A token that abandons the call.</param>
	/// <returns>A task that completes when the event has been sent.</returns>
	public Task RaiseEventAsync(string instanceId, string eventName, object eventData, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);
		ArgumentException.ThrowIfNullOrWhiteSpace(eventName);
		ArgumentNullException.ThrowIfNull(eventData);

		return _host.Client.RaiseEventAsync(instanceId, eventName, eventData, cancellationToken);
	}

	/// <summary>
	/// Polls until a value satisfies a condition, checking every 100 milliseconds. This is the only kind of wait in the tier: it ends as soon as the condition holds, and it fails, with a message that
	/// names what was waited for, at the deadline.
	/// </summary>
	/// <typeparam name="T">The polled value.</typeparam>
	/// <param name="read">Reads the value.</param>
	/// <param name="accept">Decides whether the value ends the wait.</param>
	/// <param name="deadline">The longest wait.</param>
	/// <param name="what">What is waited for, for the failure message.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>The accepted value.</returns>
	/// <exception cref="TimeoutException">The condition did not hold within the deadline.</exception>
	public static Task<T> PollAsync<T>(Func<Task<T>> read, Func<T, bool> accept, TimeSpan deadline, string what, CancellationToken cancellationToken = default) =>
		WorkflowIntegrationHost.PollAsync(read, accept, deadline, what, cancellationToken);

	/// <inheritdoc/>
	public ValueTask DisposeAsync() => _host.DisposeAsync();

	private static NetTillerDomain Domain(NetTillerDomain[] domains, string? key) => domains.First(domain => string.Equals(domain.Key, key, StringComparison.Ordinal));

	private static void ValidateDomains(IReadOnlyList<NetTillerDomain> domains)
	{
		if (domains.Count == 0)
		{
			throw new ArgumentException("A worker host needs at least one credential domain.", nameof(domains));
		}

		HashSet<string> keys = new(StringComparer.Ordinal);
		bool hasDefault = false;
		foreach (NetTillerDomain domain in domains)
		{
			ArgumentNullException.ThrowIfNull(domain);
			ArgumentNullException.ThrowIfNull(domain.Core);

			if (domain.RetriesRefusedLogins && domain.Key is not null)
			{
				throw new ArgumentException($"Only the default (key-less) credential domain may retry refused logins; the domain '{domain.Key}' has a key.", nameof(domains));
			}

			if (domain.Key is null)
			{
				if (hasDefault)
				{
					throw new ArgumentException("Only one credential domain may be the default (key-less) one.", nameof(domains));
				}

				hasDefault = true;
			}
			else if (!keys.Add(domain.Key))
			{
				throw new ArgumentException($"Two credential domains share the key '{domain.Key}'.", nameof(domains));
			}
		}
	}
}
