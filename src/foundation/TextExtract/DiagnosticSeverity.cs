// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract;

/// <summary>
/// Specifies how serious a <see cref="Diagnostic"/> is.
/// </summary>
/// <remarks>
/// <para>
/// An <see cref="Error"/> makes the operation that produced it fail. A <see cref="Warning"/> or an <see cref="Info"/>
/// accompanies a valid result and never changes it.
/// </para>
/// </remarks>
public enum DiagnosticSeverity
{
	/// <summary>
	/// An observation that needs no action, for example a rule that runs on the backtracking engine.
	/// </summary>
	Info = 0,

	/// <summary>
	/// A quality problem that does not invalidate the result, for example a field that no rule references.
	/// </summary>
	Warning = 1,

	/// <summary>
	/// A problem that makes the operation fail.
	/// </summary>
	Error = 2,
}
