// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Configuration;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.Hosting;

namespace GoldBull.Integration.NetTiller.ContainerLab.Fixtures;

/// <summary>
/// The Durable Task stack of this tier, in one process: an ASP.NET Core (Kestrel, h2c, random loopback port) Durable Task gRPC server over EF Core in-memory storage, a worker that registers the real
/// <c>NetTiller.DTFx</c> orchestrations and the real <c>NetTiller.DTFx.Activities</c> activities for one or more credential domains, and a task-hub client.
/// </summary>
/// <remarks>
/// <para>
/// A trimmed sibling of <c>DtfxHost</c> of the rest of the project (Fixtures folder): no worker restart and no PostgreSQL storage, but the same shape for
/// the parts a lab test needs. Start it with <see cref="StartAsync(NetTillerOptions, CancellationToken)"/> for the common single-device case or with
/// <see cref="StartAsync(IReadOnlyList{NetTillerDomain}, IReadOnlyList{Type}?, string?, CancellationToken)"/> for several credential domains (a mixed-vendor lab), test-only orchestrations (a parent
/// that schedules the real ones by name) and a <c>linux</c> running-configuration command. Start an orchestration with <see cref="StartOrchestrationAsync{TInput}"/>, finish it with
/// <see cref="WaitAsync{TResult}"/> (or both with <see cref="RunAsync{TInput, TResult}"/>), and watch it meanwhile with <see cref="GetHistoryAsync"/>, <see cref="WaitForHistoryAsync"/>,
/// <see cref="GetTreeAsync"/> and <see cref="WaitForTreeAsync"/>; <see cref="RaiseEventAsync"/> delivers an external event to a waiting orchestration.
/// </para>
/// <para>
/// Every finished run is scanned: neither the history, the input, the output nor the status of the run and of every child orchestration it created may contain a configured credential of ANY domain
/// (see <see cref="Secrets"/>); a leak fails the test. Every wait is a bounded poll that ends as soon as its condition holds.
/// </para>
/// <para>
/// The activity timeout is <see cref="ActivityTimeout"/> (three minutes): it must stay above the 120 s commit read timeout of the config activities, or a cut-off commit would end as
/// <c>CommitOutcomeUnknown</c> instead of its real result. <see cref="OrchestrationDeadline"/> (five minutes) is above it, so a cut-off activity surfaces as a Failed orchestration, not as the host's own timeout.
/// </para>
/// </remarks>
internal sealed partial class NetTillerWorkerHost : IAsyncDisposable
{
	/// <summary>The activity timeout every domain is registered with: above the 120 s commit read timeout of the config activities.</summary>
	public static readonly TimeSpan ActivityTimeout = TimeSpan.FromSeconds(180);

	/// <summary>The longest a test waits for an orchestration to finish by default; above <see cref="ActivityTimeout"/>.</summary>
	public static readonly TimeSpan OrchestrationDeadline = TimeSpan.FromSeconds(300);

	private static readonly TimeSpan _pollInterval = TimeSpan.FromMilliseconds(100);

	private static readonly TimeSpan _stopTimeout = TimeSpan.FromSeconds(20);

	private static readonly TimeSpan _workItemLockTimeout = TimeSpan.FromMinutes(10);

	private static readonly TypelessJsonDataConverter _converter = new();

	private readonly string _inMemoryName = "nt-clab-it-" + Guid.NewGuid().ToString("N");

	private readonly ConcurrentQueue<string> _instanceIds = new();

	private IReadOnlyList<NetTillerDomain> _domains = [];

	private WebApplication? _server;

	private ServiceProvider? _clientServices;

	private IHost? _worker;

	private NetTillerWorkerHost()
	{
	}

	/// <summary>Gets the count of the logins the worker's sessions made and the router refused; it stays at zero unless a domain sets <see cref="NetTillerDomain.RetriesRefusedLogins"/>.</summary>
	public RefusedLoginCounter Logins { get; } = new();

	/// <summary>Gets the address Kestrel bound for the Durable Task gRPC server.</summary>
	public Uri ServerAddress { get; private set; } = null!;

	/// <summary>Gets the task-hub client.</summary>
	public TaskHubClient Client { get; private set; } = null!;

	/// <summary>Gets every credential the host's secrecy scan looks for: the secrets of all domains (see <see cref="NetTillerDomain.Secrets"/>) and the private-key marker.</summary>
	public IReadOnlyList<string> Secrets => [.. _domains.SelectMany(static domain => domain.Secrets).Distinct(StringComparer.Ordinal), ClabSecretScan.PRIVATE_KEY_MARKER];

	/// <summary>Gets the ids of every orchestration started through this host, in start order.</summary>
	public IReadOnlyList<string> InstanceIds => [.. _instanceIds];

	/// <summary>Gets the configuration normalizer of the worker's container: the one that makes the hashes of the snapshots the worker takes, with the rules of every driver the worker added.</summary>
	/// <value>The normalizer. One made with its public constructor knows the built-in platforms only, so a test that asks what the worker removes from a configuration reads it here.</value>
	/// <exception cref="InvalidOperationException">The worker is not running.</exception>
	public ConfigNormalizer Normalizer => WorkerServices.GetRequiredService<ConfigNormalizer>();

	/// <summary>Gets the service provider of the worker: the container its sessions are built from.</summary>
	/// <value>The provider of the running worker.</value>
	/// <exception cref="InvalidOperationException">The worker is not running.</exception>
	public IServiceProvider WorkerServices => (_worker ?? throw new InvalidOperationException("The worker is not running.")).Services;

	/// <summary>Builds and starts a host with one default (key-less) credential domain: server, client and a worker configured for one real device connection.</summary>
	/// <param name="deviceOptions">The Core options of the single credential domain the worker's activities connect with. Every property of them is used, the host key pins and the jump host included.</param>
	/// <param name="cancellationToken">A token that abandons the start.</param>
	/// <returns>The running host; the caller disposes it.</returns>
	public static Task<NetTillerWorkerHost> StartAsync(NetTillerOptions deviceOptions, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(deviceOptions);

		return StartAsync([NetTillerDomain.Default(deviceOptions)], extraOrchestrations: null, linuxRunningConfigCommand: null, cancellationToken);
	}

	/// <summary>Builds and starts a host with any number of credential domains, test-only orchestrations and a <c>linux</c> running-configuration command.</summary>
	/// <param name="domains">The credential domains: at most one without a key, keys unique (case-sensitive). The host copies every property of their Core options (see <see cref="CopyOptions"/>).</param>
	/// <param name="extraOrchestrations">Test-only orchestration types (classes annotated with <c>[Orchestration]</c>) registered next to the real NetTiller ones, for example a parent that schedules the real orchestrations by name; <see langword="null"/> for none.</param>
	/// <param name="linuxRunningConfigCommand">The command the <c>linux</c> driver runs to read the configuration (the driver has no built-in one), shared by every domain; <see langword="null"/> leaves the driver without one.</param>
	/// <param name="cancellationToken">A token that abandons the start.</param>
	/// <returns>The running host; the caller disposes it.</returns>
	/// <exception cref="ArgumentException">There is no domain, two domains share a key, or more than one has none.</exception>
	public static Task<NetTillerWorkerHost> StartAsync(
		IReadOnlyList<NetTillerDomain> domains,
		IReadOnlyList<Type>? extraOrchestrations = null,
		string? linuxRunningConfigCommand = null,
		CancellationToken cancellationToken = default) =>
		StartCoreAsync(domains, extraOrchestrations, linuxRunningConfigCommand, configureServices: null, cancellationToken);

	/// <summary>Builds and starts a host with any number of credential domains and a hook that changes the service collection of the worker, for a test that registers the governance of the worker.</summary>
	/// <param name="domains">The credential domains: at most one without a key, keys unique (case-sensitive).</param>
	/// <param name="configureServices">A hook that changes the service collection of the worker after the NetTiller services of every domain are registered.</param>
	/// <param name="cancellationToken">A token that abandons the start.</param>
	/// <returns>The running host; the caller disposes it.</returns>
	/// <exception cref="ArgumentException">There is no domain, two domains share a key, or more than one has none.</exception>
	public static Task<NetTillerWorkerHost> StartAsync(IReadOnlyList<NetTillerDomain> domains, Action<IServiceCollection> configureServices, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(configureServices);

		return StartCoreAsync(domains, extraOrchestrations: null, linuxRunningConfigCommand: null, configureServices, cancellationToken);
	}

	private static async Task<NetTillerWorkerHost> StartCoreAsync(
		IReadOnlyList<NetTillerDomain> domains,
		IReadOnlyList<Type>? extraOrchestrations,
		string? linuxRunningConfigCommand,
		Action<IServiceCollection>? configureServices,
		CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(domains);
		ValidateDomains(domains);

		// The Durable Task gRPC server speaks plain HTTP/2 (h2c) on loopback; the client needs this switch before its first channel is created.
		AppContext.SetSwitch("System.Net.Http.SocketsHttpHandler.Http2UnencryptedSupport", true);

		NetTillerWorkerHost host = new() { _domains = [.. domains] };
		try
		{
			await host.StartServerAsync(cancellationToken).ConfigureAwait(false);
			host.CreateClient();
			await host.StartWorkerAsync(extraOrchestrations ?? [], linuxRunningConfigCommand, configureServices, cancellationToken).ConfigureAwait(false);
			return host;
		}
		catch
		{
			await host.DisposeAsync().ConfigureAwait(false);
			throw;
		}
	}

	/// <summary>Starts an orchestration without waiting for it.</summary>
	/// <typeparam name="TInput">The input type.</typeparam>
	/// <param name="name">The orchestration name.</param>
	/// <param name="version">The orchestration version.</param>
	/// <param name="input">The input.</param>
	/// <param name="instanceId">The instance id; <see langword="null"/> for a fresh unique one.</param>
	/// <returns>The instance; pass it to <see cref="WaitAsync{TResult}"/>.</returns>
	public async Task<OrchestrationInstance> StartOrchestrationAsync<TInput>(string name, string version, TInput input, string? instanceId = null)
	{
		string id = instanceId ?? "nt-clab-it-" + Guid.NewGuid().ToString("N");
		OrchestrationInstance instance = await Client.CreateOrchestrationInstanceAsync(name, version, id, input).ConfigureAwait(false);
		_instanceIds.Enqueue(id);
		return instance;
	}

	/// <summary>
	/// Waits until an orchestration has finished (completed, failed, terminated or canceled), polling its state, then checks that nothing it left behind (its own and its children's history, input, output and status)
	/// holds a credential of any domain.
	/// </summary>
	/// <typeparam name="TResult">The result type.</typeparam>
	/// <param name="instance">The instance returned by <see cref="StartOrchestrationAsync{TInput}"/>.</param>
	/// <param name="deadline">The longest wait; <see langword="null"/> for <see cref="OrchestrationDeadline"/>.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>The finished run's state and deserialized result (<see langword="default"/> unless it completed with output).</returns>
	/// <exception cref="TimeoutException">The orchestration did not finish within the deadline.</exception>
	public async Task<(OrchestrationState State, TResult? Result)> WaitAsync<TResult>(OrchestrationInstance instance, TimeSpan? deadline = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(instance);

		OrchestrationState state = await PollAsync(
			() => GetStateAsync(instance.InstanceId),
			static candidate => candidate is { OrchestrationStatus: OrchestrationStatus.Completed or OrchestrationStatus.Failed or OrchestrationStatus.Terminated or OrchestrationStatus.Canceled },
			deadline ?? OrchestrationDeadline,
			$"orchestration {instance.InstanceId} to finish",
			cancellationToken).ConfigureAwait(false) ?? throw new InvalidOperationException("Unreachable: the poll either returns a state or throws.");

		// The invariant of every run of this tier: whatever the orchestration (and every child it created) left behind holds no credential of the worker.
		IReadOnlyList<string> secrets = Secrets;
		foreach ((OrchestrationState node, ClabHistory history) in await GetTreeAsync(instance.InstanceId).ConfigureAwait(false))
		{
			string id = node.OrchestrationInstance.InstanceId;
			ClabSecretScan.AssertClean($"the history of {id}", history.Json, secrets);
			ClabSecretScan.AssertClean($"the input of {id}", node.Input, secrets);
			ClabSecretScan.AssertClean($"the output of {id}", node.Output, secrets);
			ClabSecretScan.AssertClean($"the status of {id}", node.Status, secrets);
		}

		TResult? result = state.OrchestrationStatus == OrchestrationStatus.Completed && state.Output is { Length: > 0 } output
			? _converter.Deserialize<TResult>(output)
			: default;
		return (state, result);
	}

	/// <summary>Starts an orchestration and waits for it to finish.</summary>
	/// <typeparam name="TInput">The input type.</typeparam>
	/// <typeparam name="TResult">The result type.</typeparam>
	/// <param name="name">The orchestration name.</param>
	/// <param name="version">The orchestration version.</param>
	/// <param name="input">The input.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>The finished run's state and deserialized result.</returns>
	/// <exception cref="TimeoutException">The orchestration did not finish within <see cref="OrchestrationDeadline"/>.</exception>
	public async Task<(OrchestrationState State, TResult? Result)> RunAsync<TInput, TResult>(string name, string version, TInput input, CancellationToken cancellationToken = default)
	{
		OrchestrationInstance instance = await StartOrchestrationAsync(name, version, input).ConfigureAwait(false);
		return await WaitAsync<TResult>(instance, OrchestrationDeadline, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Reads the latest state of an instance.</summary>
	/// <param name="instanceId">The instance id.</param>
	/// <returns>The state, or <see langword="null"/> when the instance does not exist yet.</returns>
	public async Task<OrchestrationState?> GetStateAsync(string instanceId)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);

		IList<OrchestrationState>? states = await Client.GetOrchestrationStateAsync(instanceId, allExecutions: false).ConfigureAwait(false);
		return states?.FirstOrDefault();
	}

	/// <summary>Reads and parses the history of the latest execution of an instance.</summary>
	/// <param name="instanceId">The instance id.</param>
	/// <returns>The parsed history, or <see langword="null"/> when the instance does not exist yet.</returns>
	public async Task<ClabHistory?> GetHistoryAsync(string instanceId)
	{
		OrchestrationState? state = await GetStateAsync(instanceId).ConfigureAwait(false);
		return state is null ? null : ClabHistory.Parse(await Client.GetOrchestrationHistoryAsync(state.OrchestrationInstance).ConfigureAwait(false));
	}

	/// <summary>Reads the history of an orchestration and, recursively, of every child orchestration it created.</summary>
	/// <param name="instanceId">The id of the root instance.</param>
	/// <returns>One entry per instance of the tree, the root first: the state and the parsed history. Children that do not exist yet are left out.</returns>
	public async Task<IReadOnlyList<(OrchestrationState State, ClabHistory History)>> GetTreeAsync(string instanceId)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);

		List<(OrchestrationState, ClabHistory)> tree = [];
		Queue<string> pending = new([instanceId]);
		while (pending.Count > 0)
		{
			OrchestrationState? state = await GetStateAsync(pending.Dequeue()).ConfigureAwait(false);
			if (state is null)
			{
				continue;
			}

			ClabHistory history = ClabHistory.Parse(await Client.GetOrchestrationHistoryAsync(state.OrchestrationInstance).ConfigureAwait(false));
			tree.Add((state, history));
			foreach (string child in history.ChildInstanceIds)
			{
				pending.Enqueue(child);
			}
		}

		return tree;
	}

	/// <summary>Polls the history of one instance until a condition on it holds (for example "the first status batch has completed").</summary>
	/// <param name="instanceId">The instance id.</param>
	/// <param name="condition">The condition on the parsed history.</param>
	/// <param name="deadline">The longest wait.</param>
	/// <param name="what">What is waited for, for the failure message.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>The history that satisfied the condition.</returns>
	/// <exception cref="TimeoutException">The condition did not hold within the deadline.</exception>
	public async Task<ClabHistory> WaitForHistoryAsync(string instanceId, Func<ClabHistory, bool> condition, TimeSpan deadline, string what, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);
		ArgumentNullException.ThrowIfNull(condition);

		ClabHistory? history = await PollAsync(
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
	public Task<IReadOnlyList<(OrchestrationState State, ClabHistory History)>> WaitForTreeAsync(
		string instanceId,
		Func<IReadOnlyList<(OrchestrationState State, ClabHistory History)>, bool> condition,
		TimeSpan deadline,
		string what,
		CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);
		ArgumentNullException.ThrowIfNull(condition);

		return PollAsync(() => GetTreeAsync(instanceId), condition, deadline, what, cancellationToken);
	}

	/// <summary>Delivers an external event to an orchestration that waits for it (a test-only parent's <c>WaitForExternalEvent</c>).</summary>
	/// <param name="instanceId">The id of the orchestration instance.</param>
	/// <param name="eventName">The event name the orchestration waits for.</param>
	/// <param name="eventData">The event payload (it is serialized like an orchestration input); pass an empty string for an event without data.</param>
	/// <returns>A task that completes when the event has been sent.</returns>
	public Task RaiseEventAsync(string instanceId, string eventName, object eventData)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);
		ArgumentException.ThrowIfNullOrWhiteSpace(eventName);
		ArgumentNullException.ThrowIfNull(eventData);

		return Client.RaiseEventAsync(new OrchestrationInstance { InstanceId = instanceId }, eventName, eventData);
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
	public static async Task<T> PollAsync<T>(Func<Task<T>> read, Func<T, bool> accept, TimeSpan deadline, string what, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(read);
		ArgumentNullException.ThrowIfNull(accept);

		using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		limit.CancelAfter(deadline);
		T last = default!;
		try
		{
			while (true)
			{
				last = await read().ConfigureAwait(false);
				if (accept(last))
				{
					return last;
				}

				await Task.Delay(_pollInterval, limit.Token).ConfigureAwait(false);
			}
		}
		catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
		{
			throw new TimeoutException($"Timed out after {deadline.TotalSeconds:F0} s waiting for {what}. Last value: {last}");
		}
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		IHost? worker = _worker;
		_worker = null;
		if (worker is not null)
		{
			try
			{
				using CancellationTokenSource limit = new(_stopTimeout);
				await worker.StopAsync(limit.Token).ConfigureAwait(false);
			}
			catch (Exception ex) when (ex is OperationCanceledException or TimeoutException)
			{
				_ = ex;
			}
			finally
			{
				worker.Dispose();
			}
		}

		if (_clientServices is not null)
		{
			await _clientServices.DisposeAsync().ConfigureAwait(false);
		}

		if (_server is not null)
		{
			try
			{
				using CancellationTokenSource stop = new(_stopTimeout);
				await _server.StopAsync(stop.Token).ConfigureAwait(false);
			}
			catch (Exception ex) when (ex is OperationCanceledException or TimeoutException)
			{
				_ = ex;
			}

			await _server.DisposeAsync().ConfigureAwait(false);
		}
	}
}
