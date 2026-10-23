// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.Fixtures;

/// <summary>
/// The canned configuration a scripted platform prints and the secrets in it that a redacted snapshot must not contain.
/// </summary>
/// <param name="Command">The command that prints the configuration (the driver default, or an explicit one for <c>linux</c>).</param>
/// <param name="Output">The lines the device prints for <paramref name="Command"/>.</param>
/// <param name="Secrets">The secret values inside <paramref name="Output"/>.</param>
/// <param name="ExplicitCommand">Whether the driver has no default configuration command, so a test must pass <paramref name="Command"/> explicitly.</param>
internal sealed record RedactionCase(string Command, IReadOnlyList<string> Output, IReadOnlyList<string> Secrets, bool ExplicitCommand = false);
