// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Data.Common;

namespace GoldBull.OpsRotaPlus.Api;

/// <summary>
/// A database failure with a PostgreSQL error code, whose message quotes the statement as a real one does.
/// </summary>
[SuppressMessage("Roslynator", "RCS1194:Implement exception constructors", Justification = "The standard constructors are there; the state is set by WithState.")]
internal sealed class FakeDbException : DbException
{
	private readonly string _sqlState = string.Empty;

	public FakeDbException()
	{
	}

	public FakeDbException(string message)
		: base(message)
	{
	}

	public FakeDbException(string message, Exception innerException)
		: base(message, innerException)
	{
	}

	public static FakeDbException WithState(string sqlState)
		=> new($"{sqlState}: INSERT INTO opsrotaplus.secret_table violates constraint secret_constraint", sqlState);

	private FakeDbException(string message, string sqlState)
		: base(message) => _sqlState = sqlState;

	public override string SqlState => _sqlState;
}
