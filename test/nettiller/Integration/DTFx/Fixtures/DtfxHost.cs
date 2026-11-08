// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.DTFx;
using GoldBull.NetTiller.DTFx.Activities;

using LLL.DurableTask.EFCore;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.Hosting;

namespace GoldBull.Integration.NetTiller.DTFx;

/// <summary>
/// The composed Durable Task stack of the tests, in one process: an ASP.NET Core (Kestrel, h2c, random loopback port) Durable Task gRPC server over EF Core storage, a worker
/// host that registers the real <c>NetTiller.DTFx</c> orchestrations and the real <c>NetTiller.DTFx.Activities</c> activities (a default and keyed credential domains) over real gRPC,
/// and a task-hub client. Devices are real SSH servers on loopback; nothing is faked between the orchestration and the wire.
/// </summary>
/// <remarks>
/// A host is owned by one test class (or one test), so tests can never see each other's instances. The worker can be stopped and started again while the server keeps
/// its storage, which is how the restart tests kill "the process that knows the orchestration". Every wait is a bounded poll.
/// </remarks>
internal sealed class DtfxHost : IAsyncDisposable
{
	/// <summary>The longest a test waits for an orchestration to finish. Orchestrations here take seconds; a defect must fail a test, not hang the run.</summary>
	public static readonly TimeSpan OrchestrationDeadline = TimeSpan.FromSeconds(120);

	// The length of the time every captured line starts with (HH:mm:ss.fff), by which an account of a run is put in order.
	private const int TIME_PREFIX_LENGTH = 12;

	private static readonly TimeSpan _pollInterval = TimeSpan.FromMilliseconds(100);

	private static readonly TimeSpan _stopTimeout = TimeSpan.FromSeconds(20);

	private static readonly TypelessJsonDataConverter _converter = new();

	private readonly DtfxHostOptions _options;

	private readonly CapturingLoggerProvider _logs = new();

	private readonly ConcurrentQueue<string> _instanceIds = new();

	private readonly string _inMemoryName = "nt-it-" + Guid.NewGuid().ToString("N");

	private WebApplication? _server;

	private ServiceProvider? _clientServices;

	private IHost? _worker;

	private DtfxHost(DtfxHostOptions options)
	{
		_options = options;
	}

	/// <summary>Gets the options the host was built with.</summary>
	public DtfxHostOptions Settings => _options;

	/// <summary>Gets the address Kestrel bound for the Durable Task gRPC server.</summary>
	public Uri ServerAddress { get; private set; } = null!;

	/// <summary>Gets the task-hub client (it talks to the server over gRPC and survives worker restarts).</summary>
	public TaskHubClient Client { get; private set; } = null!;

	/// <summary>Gets everything the worker and the server logged.</summary>
	public CapturingLoggerProvider Logs => _logs;

	/// <summary>Gets every configured credential of the worker (passwords, enable secrets) and the private-key markers: what no history, output or log may contain.</summary>
	public IReadOnlyList<string> Secrets => [.. RegisteredDomains.SelectMany(static domain => domain.Secrets).Distinct(StringComparer.Ordinal), .. SecretScan.PrivateKeyMarkers];

	/// <summary>Gets whether a worker is running.</summary>
	public bool WorkerRunning => _worker is not null;

	/// <summary>Gets the ids of every orchestration started through this host, in start order.</summary>
	public IReadOnlyList<string> InstanceIds => [.. _instanceIds];

	// A credential domain has one session protocol, so the Telnet package gets a domain of its own next to the SSH ones.
	private IReadOnlyList<DtfxDomain> RegisteredDomains => _options.AddTelnetDomain ? [.. _options.Domains, DtfxDomain.Telnet] : _options.Domains;

	/// <summary>Builds and starts a host: server, client and (unless the options say otherwise) worker.</summary>
	/// <param name="options">The options; <see langword="null"/> for the defaults.</param>
	/// <param name="cancellationToken">A token that abandons the start.</param>
	/// <returns>The running host; the caller disposes it.</returns>
	public static async Task<DtfxHost> StartAsync(DtfxHostOptions? options = null, CancellationToken cancellationToken = default)
	{
		// The Durable Task gRPC server speaks plain HTTP/2 (h2c) on loopback; the client needs this switch for it, before its first channel is created.
		AppContext.SetSwitch("System.Net.Http.SocketsHttpHandler.Http2UnencryptedSupport", true);

		StallRecorder.EnsureStarted();
		DtfxHost host = new(options ?? new DtfxHostOptions());
		try
		{
			await host.StartServerAsync(cancellationToken).ConfigureAwait(false);
			host.CreateClient();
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

	/// <summary>Starts a worker host with the NetTiller orchestrations and the activities of every credential domain.</summary>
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
		IServiceCollection services = builder.Services;

		_ = services.AddDurableTaskServerStorageGrpc(grpc => grpc.BaseAddress = ServerAddress);

		// The linux driver has no built-in "show configuration"; the registry is shared by every domain, so this one registration serves all of them.
		string linuxRunningConfig = _options.LinuxRunningConfigCommand;
		_ = services.AddNetTiller(configure: null).ConfigureDrivers(drivers => drivers.AddEveryDriver().UpdateLinuxDriver(options => options.RunningConfigCommand = linuxRunningConfig))
			.UseTextExtractTemplates(static templates => templates.AddEveryTemplate());

		foreach (DtfxDomain domain in RegisteredDomains)
		{
			DtfxDomain current = domain;
			INetTillerBuilder netTiller = services.AddNetTiller(core => ConfigureCore(current, core), current.Key);
			if (current.IsTelnet)
			{
				_ = netTiller.UseTelnetProtocol(telnet => _options.ConfigureTelnet?.Invoke(current.Key, telnet));
			}
			else
			{
				_ = netTiller.UseSshProtocol(ssh =>
				{
					ssh.HostKeyVerification = SshHostKeyVerificationMode.Strict;
					ssh.HostKeyFingerprints[ScriptedSshServer.Host] = current.Fingerprint;
					_options.ConfigureSsh?.Invoke(current.Key, ssh);
				});
			}

			_ = services.AddOptions<NetTillerActivityOptions>(current.Key ?? Options.DefaultName).Configure(activity =>
			{
				activity.ActivityTimeout = TimeSpan.FromSeconds(60);
				activity.AllowRequestConnectionOverride = true;
				_options.ConfigureActivities?.Invoke(current.Key, activity);
			});
		}

		_options.ConfigureServices?.Invoke(services);

		_ = services.AddDurableTaskWorker(worker =>
		{
			_ = worker.AddNetTillerOrchestrations();
			foreach (Type orchestration in _options.ExtraOrchestrations)
			{
				_ = worker.AddAnnotatedOrchestrationsFrom(orchestration);
			}

			foreach (DtfxDomain domain in RegisteredDomains)
			{
				_ = worker.AddNetTillerActivities(serviceKey: domain.Key);
			}
		});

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

	/// <summary>Stops the worker and releases it, leaving the server, its storage and every orchestration in place.</summary>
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

	/// <summary>
	/// Stops the worker, the client and the server and starts a new server on a new port over the same storage, then a new client. The worker stays stopped: the caller
	/// starts it again. Only durable storage (PostgreSQL) survives this; the in-memory database is gone with the server.
	/// </summary>
	/// <param name="cancellationToken">A token that abandons the restart.</param>
	/// <returns>A task that completes when the new server and client are up.</returns>
	public async Task RestartServerAsync(CancellationToken cancellationToken = default)
	{
		await StopWorkerAsync(cancellationToken).ConfigureAwait(false);
		if (_clientServices is not null)
		{
			await _clientServices.DisposeAsync().ConfigureAwait(false);
		}

		_clientServices = null;

		if (_server is not null)
		{
			WebApplication old = _server;
			_server = null;
			try
			{
				using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
				stop.CancelAfter(_stopTimeout);
				await old.StopAsync(stop.Token).ConfigureAwait(false);
			}
			catch (Exception ex) when (ex is OperationCanceledException or TimeoutException)
			{
				_ = ex;
			}

			await old.DisposeAsync().ConfigureAwait(false);
		}

		await StartServerAsync(cancellationToken).ConfigureAwait(false);
		CreateClient();
	}

	/// <summary>Starts an orchestration.</summary>
	/// <typeparam name="TInput">The input type.</typeparam>
	/// <param name="name">The orchestration name.</param>
	/// <param name="version">The orchestration version.</param>
	/// <param name="input">The input.</param>
	/// <param name="instanceId">The instance id; <see langword="null"/> for a fresh unique one.</param>
	/// <returns>The instance.</returns>
	public async Task<OrchestrationInstance> StartOrchestrationAsync<TInput>(string name, string version, TInput input, string? instanceId = null)
	{
		string id = instanceId ?? "nt-it-" + Guid.NewGuid().ToString("N");
		OrchestrationInstance instance = await Client.CreateOrchestrationInstanceAsync(name, version, id, input).ConfigureAwait(false);
		_instanceIds.Enqueue(id);
		return instance;
	}

	/// <summary>Starts an orchestration and waits for it to finish.</summary>
	/// <typeparam name="TInput">The input type.</typeparam>
	/// <typeparam name="TResult">The result type.</typeparam>
	/// <param name="name">The orchestration name.</param>
	/// <param name="version">The orchestration version.</param>
	/// <param name="input">The input.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>The finished run.</returns>
	public async Task<DtfxRun<TResult>> RunAsync<TInput, TResult>(string name, string version, TInput input, CancellationToken cancellationToken = default)
	{
		OrchestrationInstance instance = await StartOrchestrationAsync(name, version, input).ConfigureAwait(false);
		return await WaitAsync<TResult>(instance, OrchestrationDeadline, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Waits until an orchestration has finished (completed, failed, terminated), polling its state.</summary>
	/// <typeparam name="TResult">The result type.</typeparam>
	/// <param name="instance">The instance.</param>
	/// <param name="deadline">The longest wait.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>The finished run.</returns>
	public async Task<DtfxRun<TResult>> WaitAsync<TResult>(OrchestrationInstance instance, TimeSpan deadline, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(instance);

		OrchestrationState state = await PollAsync(
			() => GetStateAsync(instance.InstanceId),
			static candidate => candidate is { OrchestrationStatus: OrchestrationStatus.Completed or OrchestrationStatus.Failed or OrchestrationStatus.Terminated or OrchestrationStatus.Canceled },
			deadline,
			$"orchestration {instance.InstanceId} to finish",
			cancellationToken).ConfigureAwait(false) ?? throw new InvalidOperationException("Unreachable: the poll either returns a state or throws.");

		string history = await GetHistoryAsync(state.OrchestrationInstance).ConfigureAwait(false);

		// The invariant of every run of the suite: whatever the orchestration left behind holds no credential of the worker.
		SecretScan.AssertClean($"the history of {instance.InstanceId}", history, Secrets);
		SecretScan.AssertClean($"the input of {instance.InstanceId}", state.Input, Secrets);
		SecretScan.AssertClean($"the output of {instance.InstanceId}", state.Output, Secrets);
		SecretScan.AssertClean($"the status of {instance.InstanceId}", state.Status, Secrets);

		TResult? result = state.OrchestrationStatus == OrchestrationStatus.Completed && state.Output is { Length: > 0 } output
			? _converter.Deserialize<TResult>(output)
			: default;
		// What a failed run needs to explain itself: its own log lines, the warnings of the host (they name no instance), and the stalls of the process while it ran.
		string from = state.CreatedTime.AddSeconds(-1).ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture);
		string to = DateTime.UtcNow.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture);
		IEnumerable<string> account = [.. _logs.About(instance.InstanceId, from, to, 120), .. StallRecorder.Describe(state.CreatedTime.AddSeconds(-1), DateTime.UtcNow), StallRecorder.Process()];
		return new DtfxRun<TResult>(state, result, history, [.. account.OrderBy(static line => line[..TIME_PREFIX_LENGTH], StringComparer.Ordinal)]);
	}

	/// <summary>Reads the history of an orchestration and, recursively, of every child orchestration it created.</summary>
	/// <param name="instanceId">The id of the root instance.</param>
	/// <returns>One entry per instance of the tree, the root first: the state and the parsed history.</returns>
	public async Task<IReadOnlyList<(OrchestrationState State, DtfxHistory History)>> GetTreeAsync(string instanceId)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);

		List<(OrchestrationState, DtfxHistory)> tree = [];
		Queue<string> pending = new([instanceId]);
		while (pending.Count > 0)
		{
			OrchestrationState? state = await GetStateAsync(pending.Dequeue()).ConfigureAwait(false);
			if (state is null)
			{
				continue;
			}

			DtfxHistory history = DtfxHistory.Parse(await GetHistoryAsync(state.OrchestrationInstance).ConfigureAwait(false));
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
	/// <returns>The state, or <see langword="null"/> when the instance does not exist yet.</returns>
	public async Task<OrchestrationState?> GetStateAsync(string instanceId)
	{
		IList<OrchestrationState>? states = await Client.GetOrchestrationStateAsync(instanceId, allExecutions: false).ConfigureAwait(false);
		return states?.FirstOrDefault();
	}

	/// <summary>Reads the history of one execution as the JSON the server returns.</summary>
	/// <param name="instance">The instance (with its execution id).</param>
	/// <returns>The history JSON.</returns>
	public Task<string> GetHistoryAsync(OrchestrationInstance instance) => Client.GetOrchestrationHistoryAsync(instance);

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

		_logs.Dispose();
	}

	private static void ConfigureCore(DtfxDomain domain, NetTillerOptions options, DtfxHostOptions hostOptions)
	{
		options.Username = domain.User;
		options.Password = domain.Password;
		options.PrivilegedModeSecret = domain.Secret;
		options.ConnectionTimeout = TimeSpan.FromSeconds(10);
		options.ReadTimeout = TimeSpan.FromSeconds(10);
		options.SessionAcquireTimeout = TimeSpan.FromSeconds(10);
		options.SessionCloseTimeout = TimeSpan.FromSeconds(3);
		hostOptions.ConfigureCore?.Invoke(domain.Key, options);
	}

	private void ConfigureCore(DtfxDomain domain, NetTillerOptions options) => ConfigureCore(domain, options, _options);

	private void ConfigureLogging(ILoggingBuilder logging)
	{
		_ = logging.ClearProviders();
		_ = logging.AddProvider(_logs);
		_ = logging.SetMinimumLevel(LogLevel.Information);
		_ = logging.AddFilter("GoldBull", LogLevel.Debug);

		// The dispatchers of the framework say when each work item of an instance was fetched, renewed, released or abandoned: what a failed run needs to show whether the instance was handed out twice.
		_ = logging.AddFilter("DurableTask.Core", LogLevel.Debug);
		_ = logging.AddFilter("System.Net.Http", LogLevel.Warning);
	}

	private static void ConfigureStorage(EFCoreOrchestrationOptions storageOptions, TimeSpan? lockTimeout)
	{
		storageOptions.PollingInterval.Initial = 10;
		storageOptions.PollingInterval.Max = 50;
		if (lockTimeout is { } timeout)
		{
			storageOptions.OrchestrationLockTimeout = timeout;
			storageOptions.ActivtyLockTimeout = timeout;
		}
	}

	private async Task StartServerAsync(CancellationToken cancellationToken)
	{
		WebApplicationBuilder builder = WebApplication.CreateBuilder();
		_ = builder.Logging.ClearProviders();
		_ = builder.Logging.AddProvider(_logs);
		_ = builder.Logging.SetMinimumLevel(LogLevel.Warning);
		_ = builder.WebHost.ConfigureKestrel(kestrel => kestrel.Listen(IPAddress.Loopback, 0, listen => listen.Protocols = HttpProtocols.Http2));
		_ = builder.Services.AddGrpc();

		// A short poll keeps the orchestrations quick without a sleep anywhere: the storage wakes a waiting dispatcher within 10 to 50 milliseconds.
		TimeSpan? lockTimeout = _options.WorkItemLockTimeout;
		if (_options.PostgresConnectionString is { } connectionString)
		{
			_ = builder.Services.AddDurableTaskEFCoreStorage(storageOptions => ConfigureStorage(storageOptions, lockTimeout)).UseNpgsql(connectionString);
		}
		else
		{
			_ = builder.Services.AddDurableTaskEFCoreStorage(storageOptions => ConfigureStorage(storageOptions, lockTimeout)).UseInMemoryDatabase(_inMemoryName);
		}

		_ = builder.Services.AddDurableTaskServer(server => server.AddGrpcEndpoints());

		WebApplication app = builder.Build();
		_ = app.UseRouting();
		_ = app.MapDurableTaskServerGrpcService();

		using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		limit.CancelAfter(TimeSpan.FromSeconds(60));
		await app.StartAsync(limit.Token).ConfigureAwait(false);
		_server = app;

		string address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
		ServerAddress = new Uri(address);
	}

	private void CreateClient()
	{
		ServiceCollection services = new();
		_ = services.AddLogging(logging => logging.AddProvider(_logs).SetMinimumLevel(LogLevel.Warning));
		_ = services.AddDurableTaskServerStorageGrpc(grpc => grpc.BaseAddress = ServerAddress);
		_ = services.AddSingleton(provider => new TaskHubClient(provider.GetRequiredService<IOrchestrationServiceClient>(), _converter, provider.GetService<ILoggerFactory>()));
		_clientServices = services.BuildServiceProvider();
		Client = _clientServices.GetRequiredService<TaskHubClient>();
	}
}
