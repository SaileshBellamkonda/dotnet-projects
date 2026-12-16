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

internal sealed partial class DtfxHost
{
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
}
