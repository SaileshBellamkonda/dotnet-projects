// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Testing;

/// <summary>
/// Provides the regular expressions that use a constant pattern.
/// </summary>
internal static partial class RegexPatterns
{
	/// <summary>
	/// The pattern that matches a Dockerfile <c>FROM</c> instruction.
	/// </summary>
	private const string DockerfileFromLinePattern = "^FROM\\s+(?<arg>--\\S+\\s)*(?<image>\\S+).*";

	[GeneratedRegex(DockerfileFromLinePattern, RegexOptions.IgnoreCase)]
	public static partial Regex DockerfileFromLine();
}
