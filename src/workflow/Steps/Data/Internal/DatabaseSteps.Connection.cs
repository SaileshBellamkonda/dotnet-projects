// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Data.Internal;

internal sealed partial class DatabaseSteps
{
	/// <summary>
	/// Opens the connection. A provider can quote the connection string, password included, in the message of a failure here, so the failure holds neither that
	/// message nor the exception.
	/// </summary>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Suppression justified: whatever the provider throws may hold a part of the connection string.")]
	private async Task OpenWithoutSecretsAsync(DbConnection connection, CancellationToken cancellationToken)
	{
		try
		{
			connection.ConnectionString = _databaseOptions.ConnectionString;
			await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			throw;
		}
		catch (Exception ex)
		{
			string state = ex is DbException { SqlState: { } sqlState } ? $", SQLSTATE {sqlState}" : string.Empty;
			StepFailureException failure = new($"The database connection could not be opened ({ex.GetType().Name}{state}).", failureDetails: null);
			_logger.LogException(failure.Message, failure);
			throw failure;
		}
	}
}
