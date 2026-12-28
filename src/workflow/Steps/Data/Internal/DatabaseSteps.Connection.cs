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
			StepFailureException failure = new($"The database connection could not be opened ({DescribeWithoutText(ex)}).", failureDetails: null);
			_logger.LogException(failure.Message, failure);
			throw failure;
		}
	}

	/// <summary>
	/// Gets <see cref="DatabaseOptions.CommandTimeout"/> in whole seconds, or <see langword="null"/> when it is not set. A positive time is rounded up, so that it
	/// never becomes 0, which a provider reads as no limit. Zero and a negative time are cut toward zero.
	/// </summary>
	private int? CommandTimeoutSeconds
		=> _databaseOptions.CommandTimeout is { } timeout
			? (int)(timeout > TimeSpan.Zero ? Math.Ceiling(timeout.TotalSeconds) : timeout.TotalSeconds)
			: null;

	/// <summary>Describes an error of a provider by its type and SQL state, which hold none of the text it was given.</summary>
	private static string DescribeWithoutText(Exception exception)
		=> exception is DbException { SqlState: { } sqlState } ? $"{exception.GetType().Name}, SQLSTATE {sqlState}" : exception.GetType().Name;
}
