// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Data;

/// <summary>
/// A provider registration of its own for one test: it hands out the objects of a real provider and counts the batches. SQLite has no command builder, so it gets one
/// that quotes with double quotes, as SQL does.
/// </summary>
internal sealed class WrappingProviderFactory : DbProviderFactory, IDisposable
{
	private readonly DbProviderFactory _inner;

	public WrappingProviderFactory(DbProviderFactory inner)
	{
		_inner = inner;
		Name = $"test-{Guid.NewGuid():N}";
		DbProviderFactories.RegisterFactory(Name, this);
	}

	/// <summary>Gets the provider name to configure.</summary>
	public string Name { get; }

	/// <summary>Gets the number of batches the step has asked for.</summary>
	public int Batches { get; private set; }

	[SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "The step that asked for the batch disposes it.")]
	private DbBatch? _lastBatch;

	/// <summary>Gets the time limit of the last batch the step asked for.</summary>
	public int LastBatchTimeout() => _lastBatch!.Timeout;

	public override bool CanCreateBatch => _inner.CanCreateBatch;

	public override DbBatch CreateBatch()
	{
		Batches++;
		_lastBatch = _inner.CreateBatch();
		return _lastBatch;
	}

	public override DbConnection? CreateConnection() => _inner.CreateConnection();

	public override DbParameter? CreateParameter() => _inner.CreateParameter();

	public override DbCommandBuilder? CreateCommandBuilder() => _inner.CreateCommandBuilder() ?? new DoubleQuoteCommandBuilder();

	public void Dispose() => DbProviderFactories.UnregisterFactory(Name);

	private sealed class DoubleQuoteCommandBuilder : DbCommandBuilder
	{
		public override string QuoteIdentifier(string unquotedIdentifier)
			=> $"\"{unquotedIdentifier.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";

		protected override void ApplyParameterInfo(DbParameter parameter, DataRow row, System.Data.StatementType statementType, bool whereClause)
		{
		}

		protected override string GetParameterName(int parameterOrdinal) => throw new NotSupportedException();

		protected override string GetParameterName(string parameterName) => throw new NotSupportedException();

		protected override string GetParameterPlaceholder(int parameterOrdinal) => throw new NotSupportedException();

		protected override void SetRowUpdatingHandler(DbDataAdapter adapter)
		{
		}
	}
}
