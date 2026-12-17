// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace GoldBull.Workflow.Store;

/// <summary>What the startup check does where no database answers, and how often it is registered. Nothing here needs a database.</summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SchemaVersionCheckTests
{
	[Fact]
	public async Task Host_WithAnUnreachableDatabase_Starts_AndWarns()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;

		// Nothing listens on port 1 of the loopback address, so the connection is refused or times out.
		NpgsqlDataSource dataSource = NpgsqlDataSource.Create("Host=127.0.0.1;Port=1;Username=nobody;Password=nothing;Timeout=1");
		await using (dataSource.ConfigureAwait(true))
		{
			using SchemaCheckHost host = new(dataSource, static services => Register(services));

			await host.StartAsync(ct).ConfigureAwait(true);

			Assert.True(host.WorkerStarted);
			Assert.Single(host.Warnings);
		}
	}

	[Fact]
	public async Task Host_CancelledWhileTheDatabaseIsAsked_Throws()
	{
		// A server that accepts the connection and never answers, so that only the cancellation ends the wait.
		using TcpListener silent = new(IPAddress.Loopback, 0);
		silent.Start();
		int port = ((IPEndPoint)silent.LocalEndpoint).Port;

		NpgsqlDataSource dataSource = NpgsqlDataSource.Create($"Host=127.0.0.1;Port={port};Username=nobody;Password=nothing;Timeout=60;SSL Mode=Disable");
		await using (dataSource.ConfigureAwait(true))
		{
			using SchemaCheckHost host = new(dataSource, static services => Register(services));
			using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
			cancellation.CancelAfter(TimeSpan.FromMilliseconds(500));

			await Assert.ThrowsAnyAsync<OperationCanceledException>(() => host.StartAsync(cancellation.Token)).ConfigureAwait(true);

			Assert.False(host.WorkerStarted);
		}
	}

	[Fact]
	public void Registration_Repeated_AddsOneCheck()
	{
		ServiceCollection services = new();

		Register(services);
		Register(services);
		Register(services, "second", "other");
		services.AddPostgreSqlApiKeyStore(static options => options.Pepper = ApiKeyStoreTestPlatform.TEST_PEPPER);

		Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(IHostedService) && descriptor.ImplementationType?.Name == "SchemaVersionCheck");
	}

	private static void Register(IServiceCollection services, string? serviceKey = null, string? dataSourceKey = null)
		=> services.AddPostgreSqlWorkflowStore(static options => options.HubName = "hub", serviceKey, dataSourceKey);
}

/// <summary>A host with one data source, the registrations under test and a worker registered before them.</summary>
internal sealed class SchemaCheckHost : IDisposable
{
	private readonly IHost _host;

	private readonly Worker _worker = new();

	private readonly WarningLog _log = new();

	public SchemaCheckHost(NpgsqlDataSource dataSource, Action<IServiceCollection> register)
	{
		HostApplicationBuilder builder = Host.CreateEmptyApplicationBuilder(null);
		builder.Logging.AddProvider(_log);
		builder.Services.AddSingleton<IHostedService>(_worker);
		builder.Services.AddSingleton(dataSource);
		register(builder.Services);
		_host = builder.Build();
	}

	public bool WorkerStarted => _worker.Started;

	public IReadOnlyCollection<string> Warnings => _log.Warnings;

	public Task StartAsync(CancellationToken cancellationToken) => _host.StartAsync(cancellationToken);

	public void Dispose()
	{
		_host.Dispose();
		_log.Dispose();
	}

	private sealed class Worker : IHostedService
	{
		public bool Started { get; private set; }

		public Task StartAsync(CancellationToken cancellationToken)
		{
			Started = true;
			return Task.CompletedTask;
		}

		public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
	}

	private sealed class WarningLog : ILoggerProvider, ILogger
	{
		private readonly ConcurrentQueue<string> _warnings = new();

		public IReadOnlyCollection<string> Warnings => _warnings;

		public ILogger CreateLogger(string categoryName) => this;

		public IDisposable? BeginScope<TState>(TState state)
			where TState : notnull
			=> null;

		public bool IsEnabled(LogLevel logLevel) => true;

		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
		{
			if (logLevel == LogLevel.Warning)
			{
				_warnings.Enqueue(formatter(state, exception));
			}
		}

		public void Dispose()
		{
		}
	}
}
