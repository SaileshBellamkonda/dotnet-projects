// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Store;

/// <summary>
/// Creates <see cref="PostgreSqlWorkflowStore"/> instances for the conformance kit, sharing one fixture-provided
/// <see cref="NpgsqlDataSource"/> across every store — safe because <see cref="PostgreSqlWorkflowStore"/> never owns
/// or disposes the data source it's given, only the pool it's handed.
/// </summary>
/// <param name="dataSource">The shared data source, from <see cref="PostgreSqlContainerFixture.DataSource"/>.</param>
internal sealed class PostgreSqlWorkflowStoreFactory(NpgsqlDataSource dataSource) : IWorkflowStoreFactory
{
	/// <inheritdoc/>
	/// <remarks>
	/// Two seconds — short enough that a lease-expiry test does not need an unreasonable wait, long enough that a
	/// test renewing well ahead of expiry never races the container's own scheduling jitter.
	/// </remarks>
	public TimeSpan LeaseDuration { get; } = TimeSpan.FromSeconds(2);

	/// <inheritdoc/>
	public Task<IWorkflowStore> CreateStoreAsync(string hubName, CancellationToken cancellationToken = default)
	{
		PostgreSqlWorkflowStoreOptions options = new()
		{
			HubName = hubName,
			EnableListenNotify = false,
			LeaseDuration = LeaseDuration,
		};

		return Task.FromResult<IWorkflowStore>(new PostgreSqlWorkflowStore(dataSource, Options.Create(options), NullLogger<PostgreSqlWorkflowStore>.Instance));
	}
}
