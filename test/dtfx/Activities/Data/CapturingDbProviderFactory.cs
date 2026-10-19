// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Data.Common;

namespace GoldBull.DTFx.Activities.Data;

/// <summary>
/// A <see cref="DbProviderFactory"/> whose connections and commands record every command they create, so tests can inspect the parameters the activities hand to a provider.
/// </summary>
internal sealed class CapturingDbProviderFactory : DbProviderFactory
{
	/// <summary>
	/// Gets the commands created by the connections of this factory, in creation order.
	/// </summary>
	/// <value>The captured commands.</value>
	public List<CapturingDbCommand> Commands { get; } = [];

	/// <summary>
	/// Gets or sets the value a command returns from <see cref="DbCommand.ExecuteScalar"/>.
	/// </summary>
	/// <value>The scalar result; <c>1</c> by default.</value>
	public object? ScalarResult { get; set; } = 1;

	/// <summary>
	/// Gets or sets the number of rows a command reports from <see cref="DbCommand.ExecuteNonQuery"/>.
	/// </summary>
	/// <value>The affected row count; <c>1</c> by default.</value>
	public int RowsAffected { get; set; } = 1;

	/// <summary>
	/// Gets or sets the names of the columns of the result set a command returns from <see cref="DbCommand.ExecuteReader()"/>.
	/// </summary>
	/// <value>The column names; empty by default.</value>
	public IReadOnlyList<string> ResultColumns { get; set; } = [];

	/// <summary>
	/// Gets or sets the rows of the result set a command returns from <see cref="DbCommand.ExecuteReader()"/>.
	/// </summary>
	/// <value>The rows, one value per column and <see cref="DBNull.Value"/> for a null; empty by default.</value>
	public IReadOnlyList<object?[]> ResultRows { get; set; } = [];

	/// <summary>
	/// Gets or sets the exception every command throws when it is executed.
	/// </summary>
	/// <value>The failure to simulate, or <see langword="null"/> (the default) for commands that succeed.</value>
	public Exception? ExecuteFailure { get; set; }

	/// <inheritdoc/>
	public override DbConnection CreateConnection() => new CapturingDbConnection(this);
}
