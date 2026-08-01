// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Compliance;

/// <summary>
/// Replaces any value with an empty string; the fail-closed answer of <see cref="RedactorProvider"/> for a
/// classification it does not know.
/// </summary>
/// <remarks>
/// Kept internal on purpose: <c>Microsoft.Extensions.Compliance.Redaction</c> ships a public <c>ErasingRedactor</c> for
/// applications, and this project must not take a dependency on that package just for the fallback.
/// </remarks>
internal sealed class EraseRedactor : Redactor
{
	/// <inheritdoc />
	public override int GetRedactedLength(ReadOnlySpan<char> input) => 0;

	/// <inheritdoc />
	public override int Redact(ReadOnlySpan<char> source, Span<char> destination) => 0;
}
