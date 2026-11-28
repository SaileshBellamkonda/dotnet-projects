// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using LLL.DurableTask.EFCore;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.Hosting;

namespace GoldBull.Agent.DTFx.Test;

/// <summary>
/// The composed Durable Task stack of the sample, in one process: an ASP.NET Core Durable Task gRPC server (Kestrel over h2c on a random loopback port, EF Core in-memory storage)
/// and a worker host that registers what a test asks for and talks to the server over real gRPC. The worker host also holds the task-hub client, composed the way a runnable
/// host composes it.
/// </summary>
/// <remarks>
/// A host is owned by one test, so tests can never see each other's instances. Every wait is a bounded poll that ends as soon as its condition holds.
/// </remarks>
internal sealed class DurableTaskTestHost : IAsyncDisposable
{
	/// <summary>The longest a test waits for an orchestration to finish. The orchestrations here take a few seconds at most; a defect must fail a test, not hang the run.</summary>
	public static readonly TimeSpan OrchestrationDeadline = TimeSpan.FromSeconds(60);

	private static readonly TimeSpan _pollInterval = TimeSpan.FromMilliseconds(50);

	private static readonly TimeSpan _serverStartTimeout = TimeSpan.FromSeconds(60);

	private static readonly TimeSpan _workerStartTimeout = TimeSpan.FromSeconds(20);

	private static readonly TimeSpan _stopTimeout = TimeSpan.FromSeconds(20);

	private static readonly TypelessJsonDataConverter _converter = new();

	private readonly WebApplication _server;

	private readonly IHost _worker;

	private DurableTaskTestHost(WebApplication server, IHost worker)
	{
		_server = server;
		_worker = worker;
	}

	/// <summary>Gets the service provider of the worker host: the services the activities resolve from, and the client.</summary>
	public IServiceProvider Services => _worker.Services;

	/// <summary>Gets the task-hub client, which talks to the server over gRPC.</summary>
	public TaskHubClient Client => _worker.Services.GetRequiredService<TaskHubClient>();

	/// <summary>Builds and starts a server and a worker host.</summary>
	/// <param name="configureServices">Registers the services the activities and orchestrations resolve (the activity implementations, options, HTTP clients).</param>
	/// <param name="configureWorker">Registers the orchestrations and activities the worker runs.</param>
	/// <param name="cancellationToken">A token that abandons the start.</param>
	/// <returns>The running host; the caller disposes it.</returns>
	public static async Task<DurableTaskTestHost> StartAsync(
		Action<IServiceCollection> configureServices,
		Action<IDurableTaskWorkerBuilder> configureWorker,
		CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(configureServices);
		ArgumentNullException.ThrowIfNull(configureWorker);

		// The Durable Task gRPC server speaks plain HTTP/2 (h2c) on loopback; the client needs this switch for it, before its first channel is created.
		AppContext.SetSwitch("System.Net.Http.SocketsHttpHandler.Http2UnencryptedSupport", true);

		WebApplication server = await StartServerAsync(cancellationToken).ConfigureAwait(false);
		try
		{
			string address = server.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
			IHost worker = BuildWorker(new Uri(address), configureServices, configureWorker);
			try
			{
				using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
				limit.CancelAfter(_workerStartTimeout);
				await worker.StartAsync(limit.Token).ConfigureAwait(false);
			}
			catch
			{
				worker.Dispose();
				throw;
			}

			return new DurableTaskTestHost(server, worker);
		}
		catch
		{
			await server.DisposeAsync().ConfigureAwait(false);
			throw;
		}
	}

	/// <summary>Starts an orchestration.</summary>
	/// <param name="name">The orchestration name.</param>
	/// <param name="version">The orchestration version.</param>
	/// <param name="input">The input.</param>
	/// <returns>The instance.</returns>
	public Task<OrchestrationInstance> StartOrchestrationAsync(string name, string version, object? input)
		=> Client.CreateOrchestrationInstanceAsync(name, version, "agent-dtfx-" + Guid.NewGuid().ToString("N"), input);

	/// <summary>Waits until an orchestration has finished (completed, failed, terminated or canceled), polling its state.</summary>
	/// <param name="instance">The instance.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>The state the orchestration finished in.</returns>
	public async Task<OrchestrationState> WaitForFinishAsync(OrchestrationInstance instance, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(instance);

		OrchestrationState? state = await PollAsync(
			() => GetStateAsync(instance.InstanceId),
			static candidate => candidate is { OrchestrationStatus: OrchestrationStatus.Completed or OrchestrationStatus.Failed or OrchestrationStatus.Terminated or OrchestrationStatus.Canceled },
			OrchestrationDeadline,
			$"orchestration {instance.InstanceId} to finish",
			cancellationToken).ConfigureAwait(false);
		return state!;
	}

	/// <summary>Reads the latest state of an instance.</summary>
	/// <param name="instanceId">The instance id.</param>
	/// <returns>The state, or <see langword="null"/> when the instance does not exist (yet, or any more).</returns>
	public async Task<OrchestrationState?> GetStateAsync(string instanceId)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);

		IList<OrchestrationState>? states = await Client.GetOrchestrationStateAsync(instanceId, allExecutions: false).ConfigureAwait(false);
		return states?.FirstOrDefault();
	}

	/// <summary>Reads the history of one execution as the JSON the server returns.</summary>
	/// <param name="instance">The instance (with its execution id).</param>
	/// <returns>The history JSON.</returns>
	public Task<string> GetHistoryAsync(OrchestrationInstance instance) => Client.GetOrchestrationHistoryAsync(instance);

	/// <summary>
	/// Reads what the activities of an execution answered: the serialized result of every <c>TaskCompleted</c> event of its history, in history order.
	/// </summary>
	/// <param name="instance">The instance (with its execution id).</param>
	/// <returns>The serialized activity results.</returns>
	public async Task<IReadOnlyList<string>> GetActivityResultsAsync(OrchestrationInstance instance)
	{
		string history = await GetHistoryAsync(instance).ConfigureAwait(false);
		using JsonDocument document = JsonDocument.Parse(history);
		return
		[
			.. document.RootElement.EnumerateArray()
				.Where(static element => element.TryGetProperty("eventType", out JsonElement type) && type.GetString() == "TaskCompleted")
				.Select(static element => element.TryGetProperty("result", out JsonElement result) ? result.GetString() ?? string.Empty : string.Empty),
		];
	}

	/// <summary>
	/// Polls until a value satisfies a condition, checking every 50 milliseconds. It ends as soon as the condition holds, and it fails, with a message that names what was waited for,
	/// at the deadline.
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

	/// <summary>Decodes the custom status of an orchestration, which the orchestration wrote as a serialized string.</summary>
	/// <param name="state">The state.</param>
	/// <returns>The custom status text, or <see langword="null"/> when the orchestration wrote none.</returns>
	public static string? ReadCustomStatus(OrchestrationState state)
	{
		ArgumentNullException.ThrowIfNull(state);

		return state.Status is { Length: > 0 } status ? _converter.Deserialize<string>(status) : null;
	}

	/// <summary>Decodes the serialized output or result of an orchestration or activity with the converter the worker writes it with.</summary>
	/// <typeparam name="T">The type to decode.</typeparam>
	/// <param name="serialized">The serialized value.</param>
	/// <returns>The decoded value.</returns>
	public static T? Decode<T>(string serialized)
	{
		ArgumentNullException.ThrowIfNull(serialized);

		return _converter.Deserialize<T>(serialized);
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		try
		{
			using CancellationTokenSource stopWorker = new(_stopTimeout);
			await _worker.StopAsync(stopWorker.Token).ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is OperationCanceledException or TimeoutException)
		{
			_ = ex;
		}
		finally
		{
			_worker.Dispose();
		}

		try
		{
			using CancellationTokenSource stopServer = new(_stopTimeout);
			await _server.StopAsync(stopServer.Token).ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is OperationCanceledException or TimeoutException)
		{
			_ = ex;
		}
		finally
		{
			await _server.DisposeAsync().ConfigureAwait(false);
		}
	}

	private static async Task<WebApplication> StartServerAsync(CancellationToken cancellationToken)
	{
		WebApplicationBuilder builder = WebApplication.CreateBuilder();
		_ = builder.Logging.ClearProviders();
		_ = builder.Logging.SetMinimumLevel(LogLevel.Warning);
		_ = builder.WebHost.ConfigureKestrel(kestrel => kestrel.Listen(IPAddress.Loopback, 0, listen => listen.Protocols = HttpProtocols.Http2));
		_ = builder.Services.AddGrpc();

		// A short poll keeps the orchestrations quick without a sleep anywhere: the storage wakes a waiting dispatcher within 10 to 50 milliseconds.
		string databaseName = "agent-dtfx-" + Guid.NewGuid().ToString("N");
		_ = builder.Services.AddDurableTaskEFCoreStorage(ConfigureStorage).UseInMemoryDatabase(databaseName);
		_ = builder.Services.AddDurableTaskServer(server => server.AddGrpcEndpoints());

		WebApplication app = builder.Build();
		try
		{
			_ = app.UseRouting();
			_ = app.MapDurableTaskServerGrpcService();

			using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
			limit.CancelAfter(_serverStartTimeout);
			await app.StartAsync(limit.Token).ConfigureAwait(false);
			return app;
		}
		catch
		{
			await app.DisposeAsync().ConfigureAwait(false);
			throw;
		}
	}

	private static void ConfigureStorage(EFCoreOrchestrationOptions storageOptions)
	{
		storageOptions.PollingInterval.Initial = 10;
		storageOptions.PollingInterval.Max = 50;
	}

	private static IHost BuildWorker(Uri serverAddress, Action<IServiceCollection> configureServices, Action<IDurableTaskWorkerBuilder> configureWorker)
	{
		// Nothing is read from the environment or the working directory: no appsettings file, no console logger, only what the test registers.
		HostApplicationBuilder builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
		IServiceCollection services = builder.Services;

		_ = services.AddLogging();

		// The activities take an IMeterFactory, and DI resolution fails at dispatch time without one, which a swallowing orchestration would turn into a quietly "completed" run.
		_ = services.AddMetrics();

		_ = services.AddDurableTaskServerStorageGrpc(grpc => grpc.BaseAddress = serverAddress);

		services.TryAddSingleton(provider => new TaskHubClient(
			provider.GetRequiredService<IOrchestrationServiceClient>(),
			new TypelessJsonDataConverter(),
			provider.GetService<ILoggerFactory>()));

		configureServices(services);

		_ = services.AddDurableTaskWorker(configureWorker);

		return builder.Build();
	}
}
