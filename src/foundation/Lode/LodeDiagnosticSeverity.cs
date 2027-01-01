// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode;

/// <summary>
/// Specifies how serious a Lode diagnostic is.
/// </summary>
/// <remarks>
/// <para>
/// Only an <see cref="Error"/> makes an operation fail.
/// </para>
/// </remarks>
public enum LodeDiagnosticSeverity
{
	/// <summary>
	/// An observation that needs no action.
	/// </summary>
	Info = 0,

	/// <summary>
	/// A quality problem that does not invalidate the result.
	/// </summary>
	Warning = 1,

	/// <summary>
	/// A problem that makes the operation fail.
	/// </summary>
	Error = 2,
}
