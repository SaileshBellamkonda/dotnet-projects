// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance;

/// <summary>
/// Reads rule packs from JSON. A pack is taken as a whole or refused as a whole.
/// </summary>
/// <remarks>Messages of a refusal name the rule id and the member, never the content of the file.</remarks>
public static class ComplianceRulePackLoader
{
	/// <summary>Reads a rule pack from a stream.</summary>
	/// <param name="stream">The JSON of the pack. The caller disposes it.</param>
	/// <returns>The pack.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="stream"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidDataException">
	/// Thrown when the content is not a rule pack: an unknown member, a rule id that is used twice, a pattern that the linear engine cannot run, a literal that names a
	/// value redaction masks, or a size limit that is passed.
	/// </exception>
	public static ComplianceRulePack Load(Stream stream) => throw new NotImplementedException();

	/// <summary>Reads a rule pack from a file below a root directory.</summary>
	/// <param name="rootDirectory">The absolute path of the directory the file must lie in.</param>
	/// <param name="fileName">The path of the file, relative to <paramref name="rootDirectory"/>.</param>
	/// <returns>The pack.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is blank or <paramref name="rootDirectory"/> is not an absolute path.</exception>
	/// <exception cref="IOException">Thrown with fixed text when the file lies outside the root or cannot be read.</exception>
	/// <exception cref="InvalidDataException">Thrown when the content is not a rule pack; see <see cref="Load"/>.</exception>
	public static ComplianceRulePack LoadFile(string rootDirectory, string fileName) => throw new NotImplementedException();
}
