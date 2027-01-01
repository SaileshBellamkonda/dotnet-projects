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

internal sealed partial class NetTillerWorkerHost
{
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

	private async Task StartServerAsync(CancellationToken cancellationToken)
	{
		WebApplicationBuilder builder = WebApplication.CreateBuilder();
		_ = builder.Logging.ClearProviders();
		_ = builder.Logging.SetMinimumLevel(LogLevel.Warning);
		_ = builder.WebHost.ConfigureKestrel(kestrel => kestrel.Listen(IPAddress.Loopback, 0, listen => listen.Protocols = HttpProtocols.Http2));
		_ = builder.Services.AddGrpc();

		// A short poll keeps the orchestrations quick without a sleep anywhere: the storage wakes a waiting dispatcher within 10 to 50 milliseconds. The lock timeouts are raised far above the
		// 60 s default because the in-memory storage hands a work item that outlives its lock to a second dispatcher, which replays the orchestration on two threads and ends it as
		// NonDeterministicOrchestrationException: a real device session (a VyOS commit takes 5 to 25 s, a read that times out 30 s more) easily exceeds a minute.
		_ = builder.Services.AddDurableTaskEFCoreStorage(storageOptions =>
		{
			storageOptions.PollingInterval.Initial = 10;
			storageOptions.PollingInterval.Max = 50;
			storageOptions.OrchestrationLockTimeout = _workItemLockTimeout;
			storageOptions.ActivtyLockTimeout = _workItemLockTimeout;
		}).UseInMemoryDatabase(_inMemoryName);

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
		ServiceCollection services = [];
		_ = services.AddLogging(logging => logging.SetMinimumLevel(LogLevel.Warning));
		_ = services.AddDurableTaskServerStorageGrpc(grpc => grpc.BaseAddress = ServerAddress);
		_ = services.AddSingleton(provider => new TaskHubClient(provider.GetRequiredService<IOrchestrationServiceClient>(), _converter, provider.GetService<ILoggerFactory>()));
		_clientServices = services.BuildServiceProvider();
		Client = _clientServices.GetRequiredService<TaskHubClient>();
	}

	private async Task StartWorkerAsync(IReadOnlyList<Type> extraOrchestrations, string? linuxRunningConfigCommand, Action<IServiceCollection>? configureServices, CancellationToken cancellationToken)
	{
		HostApplicationBuilder builder = Host.CreateApplicationBuilder();
		_ = builder.Logging.SetMinimumLevel(LogLevel.Information);
		_ = builder.Logging.AddFilter("GoldBull", LogLevel.Debug);
		IServiceCollection services = builder.Services;

		_ = services.AddDurableTaskServerStorageGrpc(grpc => grpc.BaseAddress = ServerAddress);

		// The driver registry is one singleton every credential domain shares, so this one registration serves all of them. The linux driver has no built-in "show configuration".
		_ = services.AddNetTillerWithDefaultDrivers(configure: null).ConfigureDrivers(drivers => drivers.UpdateLinuxDriver(options => options.RunningConfigCommand = linuxRunningConfigCommand))
			.UseTextExtractTemplates(static templates => templates.AddEveryTemplate());

		foreach (NetTillerDomain domain in _domains)
		{
			NetTillerDomain current = domain;
			_ = services
				.AddNetTiller(core => CopyOptions(current.Core, core), current.Key)
				.UseSshProtocol(ssh => CopySshOptions(LabSshSettings.For(current.Core), ssh))
				.AddRouterOsAlgorithms(current.Core.DeviceType);
			_ = services.AddOptions<NetTillerActivityOptions>(current.Key ?? Options.DefaultName).Configure(activity =>
			{
				activity.ActivityTimeout = ActivityTimeout;
				activity.AllowRequestConnectionOverride = current.AllowRequestConnectionOverride;
			});
		}

		if (_domains.Any(static domain => domain.RetriesRefusedLogins))
		{
			_ = services.AddRefusedLoginRetry(Logins);
		}

		configureServices?.Invoke(services);

		_ = services.AddDurableTaskWorker(worker =>
		{
			_ = worker.AddNetTillerOrchestrations();
			foreach (Type orchestration in extraOrchestrations)
			{
				_ = worker.AddAnnotatedOrchestrationsFrom(orchestration);
			}

			foreach (NetTillerDomain domain in _domains)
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
}
