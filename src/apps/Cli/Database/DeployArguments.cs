// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.Database;

/// <summary>
/// The arguments of a command line, before any of them is checked against the scripts, the file system or the database.
/// </summary>
internal sealed record DeployArguments
{
	/// <summary>
	/// Gets the command.
	/// </summary>
	internal required DeployCommand Command { get; init; }

	/// <summary>
	/// Gets the selected schemas; empty selects every schema.
	/// </summary>
	internal IReadOnlyList<string> Schemas { get; init; } = [];

	/// <summary>
	/// Gets the folder of the scripts, or <see langword="null"/> to use the built-in scripts.
	/// </summary>
	internal string? ScriptFolder { get; init; }

	/// <summary>
	/// Gets the connection string of the <c>--connection</c> option, or <see langword="null"/> without it. It can hold a
	/// password, so it is never written to output.
	/// </summary>
	internal string? ConnectionString { get; init; }

	/// <summary>
	/// Gets a value indicating whether <c>--replay</c> is given.
	/// </summary>
	/// <value><see langword="true"/> when the old scripts of a schema past a break may run.</value>
	internal bool Replay { get; init; }

	/// <summary>
	/// Gets a value indicating whether <c>--dry-run</c> is given.
	/// </summary>
	/// <value><see langword="true"/> when <c>index-logs</c> only lists its work.</value>
	internal bool DryRun { get; init; }

	/// <summary>
	/// Gets the files of the <c>--public-key</c> options of <c>verify-logs</c>.
	/// </summary>
	internal IReadOnlyList<string> PublicKeys { get; init; } = [];

	/// <summary>
	/// Gets the file of the <c>--published</c> option, or <see langword="null"/> without it.
	/// </summary>
	internal string? Published { get; init; }

	// The record would print the connection string.
	/// <inheritdoc />
	public override string ToString() => Command.ToString();
}
