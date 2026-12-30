// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Workflow;

/// <summary>
/// The composed workflow stack of the tests, in one process over one real PostgreSQL database: a client that starts and reads workflows, and a worker host that
/// registers the real NetTiller workflows and the real NetTiller steps (a default and keyed credential domains). Devices are real SSH servers on loopback; nothing is
/// faked between the workflow and the wire.
/// </summary>
/// <remarks>
/// A host is owned by one test class (or one test), so tests can never see each other's instances: each gets its own hub name over the shared database. The worker
/// can be stopped and started again while the client and the database keep every instance, which is how the restart tests kill "the process that knew the workflow was
/// in flight". Every wait is a bounded poll.
/// </remarks>
internal sealed class WorkflowIntegrationHost : IAsyncDisposable
{
	/// <summary>The longest a test waits for a workflow to finish. Workflows here take seconds; a defect must fail a test, not hang the run.</summary>
	public static readonly TimeSpan WorkflowDeadline = TimeSpan.FromSeconds(120);

	private static readonly TimeSpan _pollInterval = TimeSpan.FromMilliseconds(100);

	private static readonly TimeSpan _stopTimeout = TimeSpan.FromSeconds(20);

	private readonly WorkflowHostOptions _options;

	private readonly NpgsqlDataSource _dataSource;

	private readonly string _hubName = "nt-it-" + Guid.NewGuid().ToString("N");

	private readonly CapturingLoggerProvider _logs = new();

	private readonly ConcurrentQueue<string> _instanceIds = new();

	private ServiceProvider? _clientServices;

	// The container's serializer (set when the client is built), the one the worker applies to every payload.
	private IPayloadSerializer _serializer = JsonPayloadSerializer.Default;

	private IHost? _worker;

	private WorkflowIntegrationHost(NpgsqlDataSource dataSource, WorkflowHostOptions options)
	{
		_dataSource = dataSource;
		_options = options;
	}

	/// <summary>Gets the options the host was built with.</summary>
	public WorkflowHostOptions Settings => _options;

	/// <summary>Gets the workflow client (it reads and writes the same database the worker dispatches against, and survives worker restarts).</summary>
	public IWorkflowClient Client { get; private set; } = null!;

	/// <summary>Gets the store, for reading state and history directly.</summary>
	public IWorkflowStore Store { get; private set; } = null!;

	/// <summary>Gets everything the worker logged.</summary>
	public CapturingLoggerProvider Logs => _logs;

	/// <summary>Gets every configured credential of the worker (passwords, enable secrets) and the private-key markers: what no history, output or log may contain.</summary>
	public IReadOnlyList<string> Secrets => [.. RegisteredDomains.SelectMany(static domain => domain.Secrets).Distinct(StringComparer.Ordinal), .. _options.PrivateKeyMarkers ?? SecretScan.PrivateKeyMarkers];

	/// <summary>Gets whether a worker is running.</summary>
	public bool WorkerRunning => _worker is not null;

	/// <summary>Gets the service provider of the running worker, for a test that reads a service the container of the worker holds.</summary>
	/// <value>The provider of the worker.</value>
	/// <exception cref="InvalidOperationException">No worker is running.</exception>
	public IServiceProvider WorkerServices => (_worker ?? throw new InvalidOperationException("No worker is running.")).Services;

	/// <summary>Gets the ids of every workflow started through this host, in start order.</summary>
	public IReadOnlyList<string> InstanceIds => [.. _instanceIds];

	// A credential domain has one session protocol, so the Telnet package gets a domain of its own next to the SSH ones.
	private IReadOnlyList<WorkflowDomain> RegisteredDomains => _options.AddTelnetDomain ? [.. _options.Domains, WorkflowDomain.Telnet] : _options.Domains;

	/// <summary>Builds and starts a host over a real database: a client and (unless the options say otherwise) a worker.</summary>
	/// <param name="dataSource">The database the store persists to; the caller owns it (typically a shared, collection-scoped container fixture).</param>
	/// <param name="options">The options; <see langword="null"/> for the defaults.</param>
	/// <param name="cancellationToken">A token that abandons the start.</param>
	/// <returns>The running host; the caller disposes it.</returns>
	public static async Task<WorkflowIntegrationHost> StartAsync(NpgsqlDataSource dataSource, WorkflowHostOptions? options = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(dataSource);

		WorkflowIntegrationHost host = new(dataSource, options ?? new WorkflowHostOptions());
		try
		{
			host.CreateClient();
			await host.Store.CreateIfNotExistsAsync(cancellationToken).ConfigureAwait(false);
			if (host._options.StartWorker)
			{
				await host.StartWorkerAsync(cancellationToken).ConfigureAwait(false);
			}

			return host;
		}
		catch
		{
			await host.DisposeAsync().ConfigureAwait(false);
			throw;
		}
	}

	/// <summary>Starts a worker host with the NetTiller workflows and the steps of every credential domain.</summary>
	/// <param name="cancellationToken">A token that abandons the start.</param>
	/// <returns>A task that completes when the worker is running.</returns>
	public async Task StartWorkerAsync(CancellationToken cancellationToken = default)
	{
		if (_worker is not null)
		{
			throw new InvalidOperationException("A worker is already running.");
		}

		HostApplicationBuilder builder = Host.CreateApplicationBuilder();
		ConfigureLogging(builder.Logging);
		builder.Services.AddMetrics();
		builder.Services.AddSingleton(_dataSource);
		builder.Services.AddPostgreSqlWorkflowStore(storeOptions =>
		{
			storeOptions.HubName = _hubName;
			if (_options.LeaseDuration is { } lease)
			{
				storeOptions.LeaseDuration = lease;
			}
		});

		// The linux driver has no built-in "show configuration"; the registry is shared by every domain, so this one registration serves all of them.
		string? linuxRunningConfig = _options.LinuxRunningConfigCommand;
		builder.Services.AddNetTiller(configure: null).ConfigureDrivers(drivers => drivers.AddEveryDriver().UpdateLinuxDriver(options => options.RunningConfigCommand = linuxRunningConfig))
			.UseTextExtractTemplates(static templates => templates.AddEveryTemplate());

		builder.Services.AddWorkflowWorker(workerBuilder =>
		{
			workerBuilder.AddNetTillerWorkflows();
			foreach (Type workflow in _options.ExtraWorkflows)
			{
				workerBuilder.AddAnnotatedWorkflowsFrom(workflow);
			}

			foreach (WorkflowDomain domain in RegisteredDomains)
			{
				workerBuilder.AddNetTillerSteps(serviceKey: domain.Key);
			}
		});

		foreach (WorkflowDomain domain in RegisteredDomains)
		{
			WorkflowDomain current = domain;
			string optionsName = current.Key ?? Options.DefaultName;
			builder.Services.Configure<NetTillerOptions>(optionsName, coreOptions => ConfigureCore(current, coreOptions));
			INetTillerBuilder netTiller = builder.Services.AddNetTiller(configure: null, serviceKey: current.Key);
			if (current.IsTelnet)
			{
				_ = netTiller.UseTelnetProtocol(telnet => _options.ConfigureTelnet?.Invoke(current.Key, telnet));
			}
			else
			{
				_ = netTiller.UseSshProtocol(ssh => ConfigureSsh(current, ssh));
				_options.ConfigureSshDomain?.Invoke(current.Key, netTiller);
			}

			builder.Services.Configure<NetTillerStepOptions>(optionsName, stepOptions =>
			{
				stepOptions.StepTimeout = _options.StepTimeout;
				stepOptions.AllowRequestConnectionOverride = true;
				_options.ConfigureSteps?.Invoke(current.Key, stepOptions);
			});
		}

		_options.ConfigureServices?.Invoke(builder.Services);

		IHost worker = builder.Build();
		try
		{
			using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
			limit.CancelAfter(_stopTimeout);
			await worker.StartAsync(limit.Token).ConfigureAwait(false);
		}
		catch
		{
			worker.Dispose();
			throw;
		}

		_worker = worker;
	}

	/// <summary>Stops the worker and releases it, leaving the client, the database and every workflow instance in place.</summary>
	/// <param name="cancellationToken">A token that abandons the wait for a graceful stop.</param>
	/// <returns>A task that completes when the worker is gone.</returns>
	public async Task StopWorkerAsync(CancellationToken cancellationToken = default)
	{
		IHost? worker = _worker;
		_worker = null;
		if (worker is null)
		{
			return;
		}

		try
		{
			using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
			limit.CancelAfter(_stopTimeout);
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

	/// <summary>Starts a workflow.</summary>
	/// <typeparam name="TInput">The input type.</typeparam>
	/// <param name="name">The workflow name.</param>
	/// <param name="version">The workflow version.</param>
	/// <param name="input">The input.</param>
	/// <param name="instanceId">The instance id; <see langword="null"/> for a fresh unique one.</param>
	/// <param name="cancellationToken">A token that abandons the start.</param>
	/// <returns>The started instance.</returns>
	public async Task<WorkflowInstanceId> StartWorkflowAsync<TInput>(string name, string version, TInput input, string? instanceId = null, CancellationToken cancellationToken = default)
	{
		string id = instanceId ?? "nt-it-" + Guid.NewGuid().ToString("N");
		WorkflowInstanceId instance = await Client.StartWorkflowAsync(id, name, version, input, cancellationToken).ConfigureAwait(false);
		_instanceIds.Enqueue(id);
		return instance;
	}

	/// <summary>Starts a workflow and waits for it to finish.</summary>
	/// <typeparam name="TInput">The input type.</typeparam>
	/// <typeparam name="TResult">The result type.</typeparam>
	/// <param name="name">The workflow name.</param>
	/// <param name="version">The workflow version.</param>
	/// <param name="input">The input.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>The finished run.</returns>
	public async Task<WorkflowRun<TResult>> RunAsync<TInput, TResult>(string name, string version, TInput input, CancellationToken cancellationToken = default)
	{
		WorkflowInstanceId instance = await StartWorkflowAsync(name, version, input, cancellationToken: cancellationToken).ConfigureAwait(false);
		return await WaitAsync<TResult>(instance, _options.RunDeadline ?? WorkflowDeadline, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Waits until a workflow has finished (completed, failed, terminated), following it across every continue-as-new.</summary>
	/// <typeparam name="TResult">The result type.</typeparam>
	/// <param name="instance">The instance.</param>
	/// <param name="deadline">The longest wait.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>The finished run.</returns>
	public async Task<WorkflowRun<TResult>> WaitAsync<TResult>(WorkflowInstanceId instance, TimeSpan deadline, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(instance);

		WorkflowSnapshot snapshot = await Client.WaitForCompletionAsync(instance.InstanceId, null, deadline, cancellationToken).ConfigureAwait(false)
			?? throw new TimeoutException($"Timed out after {deadline.TotalSeconds:F0} s waiting for workflow {instance.InstanceId} to finish.");

		WorkflowHistory history = WorkflowHistory.Parse(await Store.GetHistoryEventsAsync(instance.InstanceId, snapshot.Instance.ExecutionId!, cancellationToken).ConfigureAwait(false));

		// The invariant of every run of the suite: whatever the workflow left behind holds no credential of the worker.
		SecretScan.AssertClean($"the history of {instance.InstanceId}", history.Json, Secrets);
		SecretScan.AssertClean($"the input of {instance.InstanceId}", snapshot.Input, Secrets);
		SecretScan.AssertClean($"the output of {instance.InstanceId}", snapshot.Output, Secrets);
		SecretScan.AssertClean($"the status of {instance.InstanceId}", snapshot.CustomStatus, Secrets);

		TResult? result = snapshot.Status == WorkflowStatus.Completed && snapshot.Output is { Length: > 0 } output
			? (TResult?)_serializer.Deserialize(output, typeof(TResult))
			: default;
		return new WorkflowRun<TResult>(snapshot, result, history);
	}

	/// <summary>Reads and parses the history of the latest execution of an instance.</summary>
	/// <param name="instanceId">The instance id.</param>
	/// <param name="cancellationToken">A token that abandons the read.</param>
	/// <returns>The parsed history, or <see langword="null"/> when the instance does not exist yet.</returns>
	public async Task<WorkflowHistory?> GetHistoryAsync(string instanceId, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);

		WorkflowSnapshot? state = await GetStateAsync(instanceId, cancellationToken).ConfigureAwait(false);
		return state is null ? null : WorkflowHistory.Parse(await Store.GetHistoryEventsAsync(instanceId, state.Instance.ExecutionId!, cancellationToken).ConfigureAwait(false));
	}

	/// <summary>Reads the history of a workflow and, recursively, of every sub-workflow it created.</summary>
	/// <param name="instanceId">The id of the root instance.</param>
	/// <param name="cancellationToken">A token that abandons the reads.</param>
	/// <returns>One entry per instance of the tree, the root first: the state and the parsed history.</returns>
	public async Task<IReadOnlyList<(WorkflowSnapshot State, WorkflowHistory History)>> GetTreeAsync(string instanceId, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);

		List<(WorkflowSnapshot, WorkflowHistory)> tree = [];
		Queue<string> pending = new([instanceId]);
		while (pending.Count > 0)
		{
			string current = pending.Dequeue();
			WorkflowSnapshot? state = await GetStateAsync(current, cancellationToken).ConfigureAwait(false);
			if (state is null)
			{
				continue;
			}

			WorkflowHistory history = WorkflowHistory.Parse(await Store.GetHistoryEventsAsync(current, state.Instance.ExecutionId!, cancellationToken).ConfigureAwait(false));
			tree.Add((state, history));
			foreach (string child in history.ChildInstanceIds)
			{
				pending.Enqueue(child);
			}
		}

		return tree;
	}

	/// <summary>Reads the latest state of an instance.</summary>
	/// <param name="instanceId">The instance id.</param>
	/// <param name="cancellationToken">A token that abandons the read.</param>
	/// <returns>The state, or <see langword="null"/> when the instance does not exist yet.</returns>
	public Task<WorkflowSnapshot?> GetStateAsync(string instanceId, CancellationToken cancellationToken = default) =>
		Store.GetWorkflowStateAsync(instanceId, executionId: null, cancellationToken);

	/// <summary>
	/// Polls until a value satisfies a condition, checking every 100 milliseconds. This is the only kind of wait in the suite: it ends as soon as the condition holds,
	/// and it fails, with a message that names what was waited for, at the deadline.
	/// </summary>
	/// <typeparam name="T">The polled value.</typeparam>
	/// <param name="read">Reads the value.</param>
	/// <param name="accept">Decides whether the value ends the wait.</param>
	/// <param name="deadline">The longest wait.</param>
	/// <param name="what">What is waited for, for the failure message.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>The accepted value.</returns>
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

	/// <summary>
	/// Checks that a condition keeps holding for a while, every 100 milliseconds. Use it for the one thing a poll cannot prove, that something does NOT happen: it can only
	/// pass wrongly when the system is too slow to do the wrong thing in time, never fail wrongly, so it cannot make a test flaky.
	/// </summary>
	/// <param name="invariant">The condition that must hold at every check.</param>
	/// <param name="duration">How long to keep checking.</param>
	/// <param name="what">What must hold, for the failure message.</param>
	/// <param name="cancellationToken">A token that abandons the observation.</param>
	/// <returns>A task that completes when the duration has passed with the condition holding.</returns>
	public static async Task HoldsAsync(Func<bool> invariant, TimeSpan duration, string what, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(invariant);

		long start = Stopwatch.GetTimestamp();
		while (Stopwatch.GetElapsedTime(start) < duration)
		{
			Assert.True(invariant(), $"Did not hold: {what}");
			await Task.Delay(_pollInterval, cancellationToken).ConfigureAwait(false);
		}

		Assert.True(invariant(), $"Did not hold: {what}");
	}

	/// <summary>Polls a condition until it holds, checking every 100 milliseconds (see <see cref="PollAsync{T}"/>).</summary>
	/// <param name="condition">The condition.</param>
	/// <param name="deadline">The longest wait.</param>
	/// <param name="what">What is waited for, for the failure message.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>A task that completes when the condition holds.</returns>
	public static async Task UntilAsync(Func<Task<bool>> condition, TimeSpan deadline, string what, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(condition);

		_ = await PollAsync(condition, static holds => holds, deadline, what, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		await StopWorkerAsync().ConfigureAwait(false);
		if (_clientServices is not null)
		{
			await _clientServices.DisposeAsync().ConfigureAwait(false);
		}

		_logs.Dispose();
	}

	private static void ConfigureCore(WorkflowDomain domain, NetTillerOptions options, WorkflowHostOptions hostOptions)
	{
		options.Username = domain.User;
		options.Password = domain.Password;
		options.PrivilegedModeSecret = domain.Secret;
		// A loaded runner can need more than 10 seconds to accept a loopback connection, a Windows one to answer on it too.
		options.ConnectionTimeout = TimeSpan.FromSeconds(30);
		options.ReadTimeout = TimeSpan.FromSeconds(OperatingSystem.IsWindows() ? 30 : 10);
		options.SessionAcquireTimeout = TimeSpan.FromSeconds(10);
		options.SessionCloseTimeout = TimeSpan.FromSeconds(3);
		hostOptions.ConfigureCore?.Invoke(domain.Key, options);
	}

	private void ConfigureCore(WorkflowDomain domain, NetTillerOptions options) => ConfigureCore(domain, options, _options);

	private void ConfigureSsh(WorkflowDomain domain, SshOptions options)
	{
		options.HostKeyVerification = SshHostKeyVerificationMode.Strict;
		options.HostKeyFingerprints[ScriptedSshServer.Host] = domain.Fingerprint;
		_options.ConfigureSsh?.Invoke(domain.Key, options);
	}

	private void ConfigureLogging(ILoggingBuilder logging)
	{
		logging.ClearProviders();
		logging.AddProvider(_logs);
		logging.SetMinimumLevel(LogLevel.Information);
		logging.AddFilter("GoldBull", LogLevel.Debug);
	}

	private void CreateClient()
	{
		ServiceCollection services = new();
		services.AddLogging(logging => logging.AddProvider(_logs).SetMinimumLevel(LogLevel.Warning));
		services.AddSingleton(_dataSource);
		services.AddPostgreSqlWorkflowStore(storeOptions =>
		{
			storeOptions.HubName = _hubName;
			if (_options.LeaseDuration is { } lease)
			{
				storeOptions.LeaseDuration = lease;
			}
		});
		services.AddWorkflowClient();
		_clientServices = services.BuildServiceProvider();
		_serializer = _clientServices.GetRequiredService<IPayloadSerializer>();
		Store = _clientServices.GetRequiredService<IWorkflowStore>();
		Client = _clientServices.GetRequiredService<IWorkflowClient>();
	}
}
