// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.Conformance;

/// <summary>
/// One fixture of section 11.1 of the TextExtract internals specification: a device output <c>NAME.raw</c> and its expected records <c>NAME.yml</c> in the directory
/// <c>&lt;platform&gt;/&lt;command_with_underscores&gt;/</c> of a fixture tree.
/// </summary>
/// <param name="Root">The root directory of the fixture tree.</param>
/// <param name="Platform">The name of the first directory, which is the platform.</param>
/// <param name="CommandDirectory">The name of the second directory, the command with underscores for blanks.</param>
/// <param name="Name">The name of the fixture, the file name without the extension.</param>
internal sealed record ConformanceFixture(string Root, string Platform, string CommandDirectory, string Name)
{
	/// <summary>Gets the command that selects the template set in the catalog: the second directory name with <c>_</c> replaced by a blank.</summary>
	internal string Command => CommandDirectory.Replace('_', ' ');

	/// <summary>Gets the readable identifier of the fixture, <c>platform/command_directory/name</c>, which is also its path below the root without the extension.</summary>
	internal string Id => Platform + "/" + CommandDirectory + "/" + Name;

	/// <summary>Gets the path of the device output.</summary>
	internal string RawPath => Path.Combine(Root, Platform, CommandDirectory, Name + ".raw");

	/// <summary>Gets the path of the expected records.</summary>
	internal string ExpectedPath => Path.Combine(Root, Platform, CommandDirectory, Name + ".yml");

	/// <summary>Rebuilds a fixture from its identifier.</summary>
	/// <param name="root">The root directory of the fixture tree.</param>
	/// <param name="id">The identifier, <c>platform/command_directory/name</c>.</param>
	/// <returns>The fixture.</returns>
	/// <exception cref="ArgumentException">The identifier does not have three non-empty parts without a path character.</exception>
	internal static ConformanceFixture FromId(string root, string id)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(root);
		ArgumentNullException.ThrowIfNull(id);
		string[] parts = id.Split('/');
		if (parts.Length != 3 || parts.Any(static part => part.Length == 0 || part is "." or ".." || part.AsSpan().IndexOfAny('\\', ':') >= 0))
		{
			throw new ArgumentException("'" + id + "' is not a fixture identifier of the form platform/command_directory/name.", nameof(id));
		}

		return new ConformanceFixture(root, parts[0], parts[1], parts[2]);
	}
}
