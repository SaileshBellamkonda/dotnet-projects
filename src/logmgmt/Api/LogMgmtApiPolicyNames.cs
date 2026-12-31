// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt.Api;

/// <summary>The names of the authorization policies of the log API.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
public static class LogMgmtApiPolicyNames
{
	/// <summary>Searches and reads log entries of the applications the authorizer allows.</summary>
	public const string READ = "logmgmt.read";

	/// <summary>Sees and searches exception text, and filters on the property keys that are masked for others.</summary>
	public const string READ_SENSITIVE = "logmgmt.read.sensitive";

	/// <summary>Lists, places and releases legal holds and lists partitions, together with <see cref="READ"/>.</summary>
	public const string HOLDS = "logmgmt.holds";

	/// <summary>Sends entries to a configured destination. It is needed besides <see cref="READ"/>.</summary>
	public const string EXPORT = "logmgmt.export";
}
