// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Data;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;

namespace GoldBull.DTFx.Activities.Data;

/// <summary>
/// A <see cref="DbParameter"/> that is a plain property bag.
/// </summary>
internal sealed class CapturingDbParameter : DbParameter
{
	private string _parameterName = string.Empty;

	private string _sourceColumn = string.Empty;

	/// <inheritdoc/>
	public override DbType DbType { get; set; }

	/// <inheritdoc/>
	public override ParameterDirection Direction { get; set; } = ParameterDirection.Input;

	/// <inheritdoc/>
	public override bool IsNullable { get; set; }

	/// <inheritdoc/>
	[AllowNull]
	public override string ParameterName
	{
		get => _parameterName;
		set => _parameterName = value ?? string.Empty;
	}

	/// <inheritdoc/>
	public override int Size { get; set; }

	/// <inheritdoc/>
	[AllowNull]
	public override string SourceColumn
	{
		get => _sourceColumn;
		set => _sourceColumn = value ?? string.Empty;
	}

	/// <inheritdoc/>
	public override bool SourceColumnNullMapping { get; set; }

	/// <inheritdoc/>
	public override object? Value { get; set; }

	/// <inheritdoc/>
	public override void ResetDbType()
	{
	}
}
