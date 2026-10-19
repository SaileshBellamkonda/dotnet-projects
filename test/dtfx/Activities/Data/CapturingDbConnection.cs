// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Data;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;

namespace GoldBull.DTFx.Activities.Data;

/// <summary>
/// A <see cref="DbConnection"/> that opens instantly and creates <see cref="CapturingDbCommand"/> instances.
/// </summary>
/// <param name="factory">The factory that collects the created commands.</param>
internal sealed class CapturingDbConnection(CapturingDbProviderFactory factory) : DbConnection
{
	private string _connectionString = string.Empty;

	private ConnectionState _state = ConnectionState.Closed;

	/// <inheritdoc/>
	[AllowNull]
	public override string ConnectionString
	{
		get => _connectionString;
		set => _connectionString = value ?? string.Empty;
	}

	/// <inheritdoc/>
	public override string Database => "fake";

	/// <inheritdoc/>
	public override string DataSource => "fake";

	/// <inheritdoc/>
	public override string ServerVersion => "1.0";

	/// <inheritdoc/>
	public override ConnectionState State => _state;

	/// <inheritdoc/>
	public override void ChangeDatabase(string databaseName)
	{
	}

	/// <inheritdoc/>
	public override void Close() => _state = ConnectionState.Closed;

	/// <inheritdoc/>
	public override void Open() => _state = ConnectionState.Open;

	/// <inheritdoc/>
	protected override DbTransaction BeginDbTransaction(IsolationLevel isolationLevel) => throw new NotSupportedException();

	/// <inheritdoc/>
	protected override DbCommand CreateDbCommand()
	{
		CapturingDbCommand command = new(factory) { Connection = this };
		factory.Commands.Add(command);
		return command;
	}
}
