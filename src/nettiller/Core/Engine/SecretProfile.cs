// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Engine;

/// <summary>How a <see cref="SecretSet"/> finds and masks secrets.</summary>
/// <param name="AnywhereLength">The length from which a secret is masked wherever it occurs; a shorter one is masked as a token only.</param>
/// <param name="MinimumLength">The length below which a secret is not masked at all.</param>
/// <param name="Mask">The text that replaces a secret.</param>
/// <param name="ExtraRules">
/// The rules for text that leaves the session, which may hold a secret encoded or re-wrapped. A secret of several lines is also masked line by line (lines of <see cref="SecretSet.LINE_LENGTH"/> characters or more),
/// with its line breaks written as <c>\n</c>, and unwrapped, which is found whatever the width the text is wrapped at. A token is bounded on both sides, whatever its own edge characters are, and a mask beside it
/// is such a boundary.
/// </param>
internal sealed record SecretProfile(int AnywhereLength, int MinimumLength, string Mask, bool ExtraRules)
{
	/// <summary>Gets the profile of the text of a session: its logs, transcripts and exceptions.</summary>
	/// <value>The profile.</value>
	internal static SecretProfile Session { get; } = new(SecretSet.ANYWHERE_LENGTH, SecretSet.MINIMUM_LENGTH, SecretSet.MASK, ExtraRules: false);

	/// <summary>Gets the profile of the results and failures of an operation on a credential domain, see <see cref="Telemetry.SecretMasker.ForCredentialDomain"/>.</summary>
	/// <value>The profile.</value>
	internal static SecretProfile CredentialDomain { get; } = new(4, 1, "***", ExtraRules: true);
}
