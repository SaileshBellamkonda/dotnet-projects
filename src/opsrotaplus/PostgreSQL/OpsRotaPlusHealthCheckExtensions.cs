// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace GoldBull.OpsRotaPlus.Store;

/// <summary>
/// Registers the health check of the <c>opsrotaplus</c> schema.
/// </summary>
public static class OpsRotaPlusHealthCheckExtensions
{
	/// <summary>
	/// Adds a health check that reports whether the database answers and its <c>opsrotaplus</c> schema is at the version the store needs.
	/// </summary>
	/// <param name="builder">The health checks builder.</param>
	/// <param name="name">The name the check is reported under.</param>
	/// <param name="serviceKey">The service key of the <see cref="NpgsqlDataSource"/>, or <see langword="null"/> or white space for the default one.</param>
	/// <param name="tags">The tags of the check.</param>
	/// <returns><paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> or <paramref name="name"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when <paramref name="name"/> is empty or white space.</exception>
	/// <remarks>
	/// The check is opt-in: <c>AddOpsRotaPlusPostgreSQL</c> does not add it.
	/// </remarks>
	public static IHealthChecksBuilder AddOpsRotaPlusHealthChecks(
		this IHealthChecksBuilder builder,
		string name,
		string? serviceKey = null,
		params string[] tags)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentException.ThrowIfNullOrWhiteSpace(name);

		return builder.Add(new HealthCheckRegistration(
			name,
			provider => new PostgreSqlSchemaHealthCheck(
				string.IsNullOrWhiteSpace(serviceKey)
					? provider.GetRequiredService<NpgsqlDataSource>()
					: provider.GetRequiredKeyedService<NpgsqlDataSource>(serviceKey),
				"opsrotaplus",
				SchemaVersionCheck.REQUIRED_VERSION),
			failureStatus: null,
			tags));
	}
}
