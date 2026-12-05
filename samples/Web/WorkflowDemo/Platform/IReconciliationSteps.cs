// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

namespace GoldBull.Web.WorkflowDemo.Platform;

/// <summary>The shop's books and the files that are imported into them.</summary>
internal interface IReconciliationSteps
{
	/// <summary>Counts the orders of a night.</summary>
	/// <param name="night">Which night.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the number of orders.</returns>
	[Step(Name = "Reconciliation.CountOrders", Version = "V1")]
	Task<int> CountOrdersAsync(int night, CancellationToken cancellationToken = default);

	/// <summary>Counts the payments of a night.</summary>
	/// <param name="night">Which night.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the number of payments.</returns>
	[Step(Name = "Reconciliation.CountPayments", Version = "V1")]
	Task<int> CountPaymentsAsync(int night, CancellationToken cancellationToken = default);

	/// <summary>Writes down what did not match.</summary>
	/// <param name="difference">Orders without a payment.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the report's line.</returns>
	[Step(Name = "Reconciliation.Report", Version = "V1")]
	Task<string> ReportAsync(int difference, CancellationToken cancellationToken = default);

	/// <summary>Reads a batch of records.</summary>
	/// <param name="batchId">The batch.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the number of records.</returns>
	[Step(Name = "Import.ReadBatch", Version = "V1")]
	Task<int> ReadBatchAsync(string batchId, CancellationToken cancellationToken = default);

	/// <summary>Checks the batch's header.</summary>
	/// <param name="batchId">The batch.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the batch.</returns>
	[Step(Name = "Import.Validate", Version = "V1")]
	Task<string> ValidateAsync(string batchId, CancellationToken cancellationToken = default);

	/// <summary>Loads the records. The first attempt for a batch since the demo started fails.</summary>
	/// <param name="batchId">The batch.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the batch.</returns>
	[Step(Name = "Import.LoadRecords", Version = "V1")]
	Task<string> LoadRecordsAsync(string batchId, CancellationToken cancellationToken = default);
}

/// <summary>
/// Books that only write down what they were asked. Loading a batch fails the first time, as if one record were broken
/// and somebody repaired the file before the next attempt: that is what a rewind or a run again then finds.
/// </summary>
/// <remarks>Which batches were already tried is remembered in memory, so after a restart of the demo a batch fails once more.</remarks>
/// <param name="logger">Where it writes.</param>
internal sealed class ReconciliationSteps(ILogger<ReconciliationSteps> logger) : IReconciliationSteps
{
	private readonly ConcurrentDictionary<string, bool> _repaired = new(StringComparer.Ordinal);

	/// <inheritdoc/>
	public Task<int> CountOrdersAsync(int night, CancellationToken cancellationToken = default) => Task.FromResult(120 + night);

	/// <inheritdoc/>
	public Task<int> CountPaymentsAsync(int night, CancellationToken cancellationToken = default) => Task.FromResult(120);

	/// <inheritdoc/>
	public Task<string> ReportAsync(int difference, CancellationToken cancellationToken = default)
		=> Task.FromResult(FormattableString.Invariant($"{difference} orders have no payment."));

	/// <inheritdoc/>
	public Task<int> ReadBatchAsync(string batchId, CancellationToken cancellationToken = default) => Task.FromResult(10);

	/// <inheritdoc/>
	public Task<string> ValidateAsync(string batchId, CancellationToken cancellationToken = default) => Task.FromResult(batchId);

	/// <inheritdoc/>
	public Task<string> LoadRecordsAsync(string batchId, CancellationToken cancellationToken = default)
	{
		if (_repaired.TryAdd(batchId, true))
		{
			throw new InvalidDataException($"Record 7 of batch '{batchId}' is broken. Repair the file, then rewind the instance.");
		}

		DemoLog.FakeCall(logger, "batch loaded", batchId);
		return Task.FromResult(batchId);
	}
}
