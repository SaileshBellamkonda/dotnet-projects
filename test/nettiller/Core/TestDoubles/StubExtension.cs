// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// A platform extension for tests: a key, a value that decides equality, and the problems it reports when it is validated.
/// </summary>
/// <param name="Key">The key of the extension.</param>
/// <param name="Value">What tells two extensions of one key apart; two stubs with the same key and value are equal.</param>
internal sealed record StubExtension(string Key, string Value = "") : IPlatformExtension
{
	/// <summary>Gets the member paths, relative to the path of the extension, at which <see cref="Validate"/> reports a violation.</summary>
	/// <value>None by default, which makes the extension valid.</value>
	public IReadOnlyList<string> Problems { get; init; } = [];

	/// <inheritdoc/>
	public void Validate(string path, ICollection<PlatformViolation> violations)
	{
		foreach (string problem in Problems)
		{
			violations.Add(new PlatformViolation($"{path}.{problem}", "The stub is broken."));
		}
	}
}
