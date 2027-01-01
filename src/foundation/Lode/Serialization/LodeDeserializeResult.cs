// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Diagnostics;

namespace GoldBull.Lode.Serialization;

/// <summary>
/// The outcome of reading one document into a type.
/// </summary>
/// <typeparam name="T">The type.</typeparam>
public sealed class LodeDeserializeResult<T>
{
	internal LodeDeserializeResult(bool succeeded, T? value, IReadOnlyList<LodeDiagnostic> diagnostics)
	{
		Succeeded = succeeded;
		Value = value;
		Diagnostics = diagnostics;
	}

	/// <summary>Gets a value indicating whether the document was read without an error.</summary>
	/// <value>Whether it was.</value>
	public bool Succeeded { get; }

	/// <summary>Gets the value.</summary>
	/// <value><see langword="default"/> when the read failed.</value>
	public T? Value { get; }

	/// <summary>Gets the diagnostics of reading and binding.</summary>
	/// <value>Errors and warnings; empty when there are none.</value>
	public IReadOnlyList<LodeDiagnostic> Diagnostics { get; }
}
