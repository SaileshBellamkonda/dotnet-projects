// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance;

/// <summary>
/// Reads rule packs from JSON. A pack is taken as a whole or refused as a whole.
/// </summary>
/// <remarks>
/// <para>
/// The JSON is strict: an unknown or repeated member, a comment and a trailing comma are refused, and member names are written in camel case. A file has at most
/// 1 MiB, 1000 rules, 5000 patterns of at most 1024 characters each, and 8 sections inside one another. Every expression is compiled with the linear engine, and
/// the pack records the SHA-256 of its bytes.
/// </para>
/// <para>
/// A literal that names a value redaction masks is refused, because the engine only sees redacted text. It is tested with the built-in rules and with the patterns
/// that <see cref="ConfigArchiveOptions.UncoveredPlatforms"/> names for the device types the rule applies to, or for all of them when it names none. Rules that a
/// host adds to a container, and <c>NetTillerOptions.SecretLinePatterns</c>, are not seen here.
/// </para>
/// <para>Messages of a refusal name the rule id and the member, never the content of the file.</para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
public static class ComplianceRulePackLoader
{
	internal const int MAX_PACK_BYTES = 1024 * 1024;

	internal const int MAX_RULES = 1000;

	internal const int MAX_PATTERNS = 5000;

	internal const int MAX_PATTERN_CHARS = 1024;

	internal const int MAX_SECTION_DEPTH = 8;

	/// <summary>Reads a rule pack from a stream.</summary>
	/// <param name="stream">The JSON of the pack. The caller disposes it.</param>
	/// <param name="archive">The options of the archive the rules will read, for the patterns of the platforms without a built-in rule; <see langword="null"/> when there are none.</param>
	/// <returns>The pack.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="stream"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when a platform pattern of <paramref name="archive"/> is not a valid regular expression.</exception>
	/// <exception cref="InvalidDataException">
	/// Thrown when the content is not a rule pack: an unknown member, a rule id that is used twice, a pattern that the linear engine cannot run, a literal that names a
	/// value redaction masks, or a size limit that is passed.
	/// </exception>
	public static ComplianceRulePack Load(Stream stream, ConfigArchiveOptions? archive = null)
	{
		ArgumentNullException.ThrowIfNull(stream);

		return new RulePackBuilder(archive).Build(ReadBounded(stream));
	}

	/// <summary>Reads a rule pack from a file below a root directory.</summary>
	/// <param name="rootDirectory">The absolute path of the directory the file must lie in.</param>
	/// <param name="fileName">The path of the file, relative to <paramref name="rootDirectory"/>.</param>
	/// <param name="archive">The options of the archive the rules will read; see <see cref="Load"/>.</param>
	/// <returns>The pack.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is blank or <paramref name="rootDirectory"/> is not an absolute path.</exception>
	/// <exception cref="IOException">Thrown with fixed text when the file lies outside the root or cannot be read.</exception>
	/// <exception cref="InvalidDataException">Thrown when the content is not a rule pack; see <see cref="Load"/>.</exception>
	public static ComplianceRulePack LoadFile(string rootDirectory, string fileName, ConfigArchiveOptions? archive = null)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(rootDirectory);
		ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
		if (!Path.IsPathFullyQualified(rootDirectory))
		{
			throw new ArgumentException("The root of the rule pack must be an absolute path.", nameof(rootDirectory));
		}

		return new RulePackBuilder(archive).Build(ReadFile(rootDirectory, fileName));
	}

	// The bytes of a file below a root, confined and bounded.
	internal static byte[] ReadFile(string rootDirectory, string fileName)
	{
		byte[] content;
		using (FileStream stream = RulePackFile.Open(rootDirectory, fileName))
		{
			try
			{
				content = ReadBounded(stream);
			}
			catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
			{
				// The message of a failed read can end with the path of the file.
				throw RulePackFile.Unavailable();
			}
		}

		return content;
	}

	// One byte more than the limit is asked for, so that a stream without a length, or without an end, is judged by what it gives.
	internal static byte[] ReadBounded(Stream stream)
	{
		byte[] buffer = new byte[MAX_PACK_BYTES + 1];
		int read = stream.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false);

		return read > MAX_PACK_BYTES
			? throw new InvalidDataException("The rule pack is refused: it is larger than 1 MiB.")
			: buffer[..read];
	}
}
