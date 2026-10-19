// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Data;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;

namespace GoldBull.DTFx.Activities.Data;

/// <summary>
/// A <see cref="DbCommand"/> that executes nothing and keeps the parameters it was given.
/// </summary>
/// <param name="factory">The factory that supplies the affected row count, the scalar result and the result set.</param>
internal sealed class CapturingDbCommand(CapturingDbProviderFactory factory) : DbCommand
{
	private string _commandText = string.Empty;

	/// <inheritdoc/>
	[AllowNull]
	public override string CommandText
	{
		get => _commandText;
		set => _commandText = value ?? string.Empty;
	}

	/// <inheritdoc/>
	public override int CommandTimeout { get; set; }

	/// <inheritdoc/>
	public override CommandType CommandType { get; set; }

	/// <inheritdoc/>
	public override bool DesignTimeVisible { get; set; }

	/// <inheritdoc/>
	public override UpdateRowSource UpdatedRowSource { get; set; }

	/// <inheritdoc/>
	protected override DbConnection? DbConnection { get; set; }

	/// <inheritdoc/>
	protected override DbParameterCollection DbParameterCollection { get; } = new CapturingDbParameterCollection();

	/// <inheritdoc/>
	protected override DbTransaction? DbTransaction { get; set; }

	/// <summary>
	/// Gets how often the command was prepared, synchronously or asynchronously.
	/// </summary>
	/// <value>The number of calls to <see cref="Prepare"/> and <see cref="PrepareAsync(CancellationToken)"/>.</value>
	public int PrepareCalls { get; private set; }

	/// <summary>
	/// Gets the parameter with the given name, as the activity configured it.
	/// </summary>
	/// <param name="name">The parameter name.</param>
	/// <returns>The captured parameter.</returns>
	public DbParameter Parameter(string name) => Parameters[name];

	/// <inheritdoc/>
	public override void Cancel()
	{
	}

	/// <inheritdoc/>
	public override int ExecuteNonQuery()
	{
		ThrowConfiguredFailure();
		return factory.RowsAffected;
	}

	/// <inheritdoc/>
	public override object? ExecuteScalar()
	{
		ThrowConfiguredFailure();
		return factory.ScalarResult;
	}

	/// <inheritdoc/>
	public override void Prepare() => PrepareCalls++;

	/// <inheritdoc/>
	public override Task PrepareAsync(CancellationToken cancellationToken = default)
	{
		PrepareCalls++;
		return Task.CompletedTask;
	}

	/// <inheritdoc/>
	protected override DbParameter CreateDbParameter() => new CapturingDbParameter();

	/// <inheritdoc/>
	protected override DbDataReader ExecuteDbDataReader(CommandBehavior behavior)
	{
		ThrowConfiguredFailure();
		return new CapturingDbDataReader(factory.ResultColumns, factory.ResultRows);
	}

	private void ThrowConfiguredFailure()
	{
		if (factory.ExecuteFailure is { } failure)
		{
			throw failure;
		}
	}
}
