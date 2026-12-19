// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DTFx.Activities.Data;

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
	/// Gets or sets a value indicating whether a date-shaped text value in the parameters of a command is handed to the provider as a <see cref="DateTime"/> in UTC.
	/// </summary>
	/// <value><see langword="true"/> (the default) to convert date-shaped text to <see cref="DateTime"/>; <see langword="false"/> to hand every string to the provider unchanged.</value>
	/// <remarks>
	/// <para>
	/// The arguments of an activity are JSON, which has no date type, so a parameter of the activity's <c>Dictionary&lt;string, object?&gt;</c> arrives as text. When this option is <see langword="true"/>, a string that Newtonsoft.Json recognises as a date (ISO 8601 such as <c>2026-01-01T10:00:00+05:30</c>, or the form <c>/Date(1767225600000)/</c>) becomes a <see cref="DateTime"/> of <see cref="DateTimeKind.Utc"/>, and an array whose elements are all such strings becomes a <see cref="List{T}"/> of <see cref="DateTime"/>. This is what the framework delivered before argument text was kept verbatim, so existing callers keep working.
	/// </para>
	/// <para>
	/// A text value that merely looks like a date is converted too, as it always was. Set this option to <see langword="false"/> when text parameters can hold such values; the strings then reach the provider unchanged, and a timestamp parameter has to be converted in <see cref="ConfigureDbParameter"/> or in the SQL (for example <c>CAST(@since AS timestamptz)</c>).
	/// </para>
	/// </remarks>
	public bool ParseDateParameters { get; set; } = true;

	/// <summary>The most rows a query returns when the host does not set <see cref="MaxRows"/>.</summary>
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
	public const int DEFAULT_MAX_ROWS = 10_000;

	/// <summary>
	/// Gets or sets the largest number of rows a query may return.
	/// </summary>
	/// <value>The row limit, at least 1, or <see langword="null"/> for no limit. Defaults to <see cref="DEFAULT_MAX_ROWS"/> (10000); set <see langword="null"/> to remove the bound.</value>
	/// <remarks>
	/// <para>
	/// A query buffers its whole result in memory, and that result becomes part of the orchestration history, so a query that can return many rows should have a bound. The activity reads one row past the limit to detect a larger result and then fails with a task failure that names this option and the limit; it never returns a truncated result. The command has run by then, so a statement that changes data and returns rows keeps its effect.
	/// </para>
	/// <para>
	/// The limit applies to the query activity only. A value below 1 is refused with an <see cref="ArgumentOutOfRangeException"/> when the activities are created.
	/// </para>
	/// </remarks>
	public int? MaxRows { get; set; } = DEFAULT_MAX_ROWS;
}
