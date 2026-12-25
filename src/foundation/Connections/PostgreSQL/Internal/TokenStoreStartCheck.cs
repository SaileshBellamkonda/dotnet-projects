// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Http;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace GoldBull.Connections.PostgreSQL.Internal;

/// <summary>Stops the host, before any worker starts, when the token store cannot be used.</summary>
/// <param name="services">The services of the host.</param>
internal sealed class TokenStoreStartCheck(IServiceProvider services) : IHostedLifecycleService
{
	/// <inheritdoc />
	public Task StartingAsync(CancellationToken cancellationToken) =>
		services.GetRequiredService<IOAuth2TokenStore>() is PostgreSqlOAuth2TokenStore store
			? store.CheckAsync(cancellationToken)
			: throw new InvalidOperationException(
				$"Another {nameof(IOAuth2TokenStore)} is registered after the PostgreSQL token store. Register one token store only.");

	/// <inheritdoc />
	public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

	/// <inheritdoc />
	public Task StartedAsync(CancellationToken cancellationToken) => Task.CompletedTask;

	/// <inheritdoc />
	public Task StoppingAsync(CancellationToken cancellationToken) => Task.CompletedTask;

	/// <inheritdoc />
	public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

	/// <inheritdoc />
	public Task StoppedAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
