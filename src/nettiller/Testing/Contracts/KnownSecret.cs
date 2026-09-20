// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing.Contracts;

/// <summary>
/// A reference that a secret decoder knows, and the value it decodes it to.
/// </summary>
/// <param name="Reference">The part of the credential value after <c>secret:&lt;scheme&gt;:</c>, exactly as written.</param>
/// <param name="Value">The value the decoder answers for the reference, exactly as it is to be used.</param>
public sealed record KnownSecret(string Reference, string Value)
{
	/// <summary>Returns a fixed redacted representation, so that a failure message never carries the reference or the value.</summary>
	/// <returns>The string <c>KnownSecret { redacted }</c>.</returns>
	public override string ToString() => "KnownSecret { redacted }";
}
