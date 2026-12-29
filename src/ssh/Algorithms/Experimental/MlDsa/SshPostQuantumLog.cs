// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Algorithms.Experimental.MlDsa;

/// <summary>The log messages of the draft algorithms, with the event ids from 17100 on.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal static partial class SshPostQuantumLog
{
	public const string CATEGORY = "GoldBull.Ssh.Algorithms.Experimental";

	[LocalizedLoggerMessage(17100, LogLevel.Warning, "The platform has no {Algorithm}, so these names are not offered: {Names}.")]
	public static partial void NotOffered(ILogger? logger, string algorithm, string names);
}
