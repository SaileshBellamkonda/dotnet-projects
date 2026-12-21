// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.Database;

/// <summary>
/// Reads the installed versions of a database and applies the pending scripts.
/// </summary>
/// <remarks>
/// <para>
/// A script is pending when its number is above the installed version of its schema. Each pending script is sent whole in a
/// transaction of its own, in the order of <see cref="ScriptCatalog.Order"/>, and the first failure stops the run. No grant is
/// issued and no role is created; that is left to the scripts and to the operator.
/// </para>
/// <para>
/// A selection of schemas includes the schemas they depend on, and an empty selection means every schema.
/// </para>
/// </remarks>
internal sealed class DeploymentRunner
{
	/// <summary>
	/// The application name of the connections, which the scripts record as the actor in <c>core.schema_versions</c>.
	/// </summary>
	internal const string APPLICATION_NAME = "goldbull-db";

	private readonly IScriptSource _source;

	private readonly string _connectionString;

	/// <summary>
	/// Initializes a new instance of the <see cref="DeploymentRunner"/> class. No connection is opened.
	/// </summary>
	/// <param name="source">The schema file and the scripts.</param>
	/// <param name="connectionString">The connection string of the database. It is never written to output.</param>
	internal DeploymentRunner(IScriptSource source, string connectionString)
	{
		_source = source;
		_connectionString = connectionString;
	}

	/// <summary>
	/// Reads the installed and available version of each selected schema.
	/// </summary>
	/// <param name="schemas">The selected schemas.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns one entry for each schema, dependencies first.</returns>
	internal Task<IReadOnlyList<SchemaStatus>> GetStatusAsync(IReadOnlyCollection<string> schemas, CancellationToken cancellationToken = default) =>
		throw new NotImplementedException();

	/// <summary>
	/// Lists the pending scripts without changing the database.
	/// </summary>
	/// <param name="schemas">The selected schemas.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the scripts that <see cref="ApplyAsync"/> would run, in order.</returns>
	internal Task<IReadOnlyList<DatabaseScript>> PlanAsync(IReadOnlyCollection<string> schemas, CancellationToken cancellationToken = default) =>
		throw new NotImplementedException();

	/// <summary>
	/// Applies the pending scripts while holding a lock that makes concurrent deployments of the same database wait.
	/// </summary>
	/// <param name="schemas">The selected schemas.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the scripts that were applied and the failure that stopped the run.</returns>
	internal Task<DeploymentResult> ApplyAsync(IReadOnlyCollection<string> schemas, CancellationToken cancellationToken = default) =>
		throw new NotImplementedException();
}
