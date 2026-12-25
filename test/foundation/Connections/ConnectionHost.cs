// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Connections;

/// <summary>A container with the connections of a configuration.</summary>
internal sealed class ConnectionHost : IDisposable
{
	private readonly ServiceProvider _services;

	public ConnectionHost(IDictionary<string, string?> settings, Action<IServiceCollection>? before = null, Action<IServiceCollection>? after = null)
	{
		IConfigurationRoot configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
		Configuration = configuration;
		ServiceCollection services = new();
		before?.Invoke(services);
		_ = services.AddConnections(configuration);
		after?.Invoke(services);
		_services = services.BuildServiceProvider();
	}

	public IConfiguration Configuration { get; }

	public IServiceProvider Services => _services;

	public IConnectionSource Source => _services.GetRequiredService<IConnectionSource>();

	public IConnectionSecrets Secrets => _services.GetRequiredService<IConnectionSecrets>();

	public async Task<ConnectionDefinition> GetAsync(string name) =>
		await Source.GetAsync(name, TestContext.Current.CancellationToken).ConfigureAwait(false)
		?? throw new InvalidOperationException("The connection is not defined.");

	public async Task<string?> ReadAsync(string key, string name = "crm") =>
		await Secrets.ReadAsync(await GetAsync(name).ConfigureAwait(false), key, TestContext.Current.CancellationToken).ConfigureAwait(false);

	public async Task<IReadOnlyList<string>> ReadRotatingAsync(string key, string name = "crm") =>
		await Secrets.ReadRotatingAsync(await GetAsync(name).ConfigureAwait(false), key, TestContext.Current.CancellationToken).ConfigureAwait(false);

	public void Dispose() => _services.Dispose();
}
