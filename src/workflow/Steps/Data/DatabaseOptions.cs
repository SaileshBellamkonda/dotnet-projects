// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Data;

/// <summary>
/// Configuration options for database connectivity and command customization.
/// </summary>
/// <remarks>
/// Provider-agnostic database settings for connection strings, provider selection, and command/parameter customization. Store connection strings securely using application secrets or environment variables.
/// </remarks>
public sealed class DatabaseOptions
{
	/// <summary>
	/// Gets or sets the connection string used to connect to the database.
	/// </summary>
	/// <value>A <see langword="string"/> containing the database connection string.</value>
	[Required]
	public string ConnectionString { get; set; } = default!;

	/// <summary>
	/// Gets or sets the database provider name (e.g., "System.Data.SqlClient").
	/// </summary>
	/// <value>A <see langword="string"/> representing the provider invariant name.</value>
	[Required]
	public string ProviderName { get; set; } = default!;

	/// <summary>
	/// Gets or sets an optional action to configure a <see cref="DbParameter"/> before it is used.
	/// </summary>
	/// <value>An <see cref="Action{DbParameter}"/> delegate for parameter customization, or <see langword="null"/>.</value>
	public Action<DbParameter>? ConfigureDbParameter { get; set; }

	/// <summary>
	/// Gets or sets an optional action to configure a <see cref="DbCommand"/> before it is executed.
	/// </summary>
	/// <value>An <see cref="Action{DbCommand}"/> delegate for command customization, or <see langword="null"/>.</value>
	public Action<DbCommand>? ConfigureDbCommand { get; set; }

	/// <summary>
	/// Gets or sets how long a command may run before the provider cancels it, or <see langword="null"/> to use the provider's own default.
	/// </summary>
	/// <value>A <see cref="TimeSpan"/> applied to <see cref="DbCommand.CommandTimeout"/> in whole seconds, or <see langword="null"/>.</value>
	/// <remarks>
	/// <para>
	/// A positive time is rounded up to the next whole second. Zero, and a negative time above -1 second such as <see cref="Timeout.InfiniteTimeSpan"/>, become
	/// 0, which most providers read as no limit. A negative time of one second or more is handed to the provider, which may refuse it.
	/// </para>
	/// <para>
	/// Applied before <see cref="ConfigureDbCommand"/> runs, so that delegate can still override it per command.
	/// This is a provider-enforced timeout distinct from <see cref="CancellationToken"/> cooperative cancellation:
	/// a provider that ignores its own cancellation token still respects this, and a caller that wants a longer
	/// wall-clock bound than the token that will actually run the command should set both.
	/// </para>
	/// </remarks>
	public TimeSpan? CommandTimeout { get; set; }

	/// <summary>The most rows a query returns when the host does not set <see cref="MaxRows"/>.</summary>
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
	public const int DEFAULT_MAX_ROWS = 10_000;

	/// <summary>
	/// Gets or sets the largest number of rows a query may return, or <see langword="null"/> for no limit.
	/// </summary>
	/// <value>An <see langword="int"/> of at least 1, or <see langword="null"/> for no limit. Defaults to <see cref="DEFAULT_MAX_ROWS"/> (10000).</value>
	/// <remarks>
	/// <para>
	/// <see cref="IDatabaseSteps.ExecuteQueryV2Async"/> buffers its whole result in memory and the result is recorded in the
	/// workflow history, so this is the bound on both. A result with more rows fails the step; it is never cut short.
	/// </para>
	/// <para>
	/// The command has run by the time the rows are counted, so a statement that changes data and returns rows keeps its
	/// effect. Set <see langword="null"/> to remove the bound. A value below 1 is refused when the steps are created.
	/// </para>
	/// </remarks>
	public int? MaxRows { get; set; } = DEFAULT_MAX_ROWS;

	/// <summary>The most rows a bulk insert takes when the host does not set <see cref="MaxBulkRows"/>.</summary>
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
	public const int DEFAULT_MAX_BULK_ROWS = 100_000;

	/// <summary>
	/// Gets or sets the largest number of rows one bulk insert may take, or <see langword="null"/> for no limit.
	/// </summary>
	/// <value>An <see langword="int"/> of at least 1, or <see langword="null"/> for no limit. Defaults to <see cref="DEFAULT_MAX_BULK_ROWS"/> (100000).</value>
	/// <remarks>
	/// The rows of a bulk insert are step input, which is kept in the workflow history, and they are all inserted in one transaction. A step with more rows fails
	/// before it connects. A value below 1 is refused when the steps are created.
	/// </remarks>
	public int? MaxBulkRows { get; set; } = DEFAULT_MAX_BULK_ROWS;

	/// <summary>Gets the folders an export may write its file to.</summary>
	/// <value>Absolute paths. With none, which is the default, every export is refused.</value>
	public IList<string> AllowedRoots { get; } = [];

	/// <summary>The largest file an export writes when the host does not set <see cref="MaxExportBytes"/>.</summary>
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
	public const long DEFAULT_MAX_EXPORT_BYTES = 1_073_741_824;

	/// <summary>
	/// Gets or sets the largest file one export may write, or <see langword="null"/> for no limit.
	/// </summary>
	/// <value>A number of bytes of at least 1, or <see langword="null"/> for no limit. Defaults to <see cref="DEFAULT_MAX_EXPORT_BYTES"/> (1 GiB).</value>
	/// <remarks>
	/// An export that would pass the limit fails and leaves no file behind, and a file it was to replace stays as it was. A value below 1 is refused when the
	/// steps are created.
	/// </remarks>
	public long? MaxExportBytes { get; set; } = DEFAULT_MAX_EXPORT_BYTES;
}
