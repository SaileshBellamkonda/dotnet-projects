// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Modules.K3s;

/// <summary>
/// Provides the regular expressions that use a constant pattern.
/// </summary>
/// <remarks>
/// .NET 7 and later generate the regular expressions at compile time with
/// <c>GeneratedRegex</c>. On .NET Standard, which does not support the source
/// generator, each regular expression is created at runtime on its first use.
/// </remarks>
internal static partial class RegexPatterns
{
	/// <summary>
	/// The pattern that matches the server address of the Kubeconfig cluster entry.
	/// </summary>
	private const string KubeconfigServerPattern = "server:\\s?[:/\\.\\d\\w]+";

	[GeneratedRegex(KubeconfigServerPattern)]
	public static partial Regex KubeconfigServer();
}
