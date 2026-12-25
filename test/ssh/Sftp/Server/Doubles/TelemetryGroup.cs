// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Ssh.Sftp.Server.Tests.Doubles;

/// <summary>
/// The tests that listen to the telemetry of the SFTP server. They run alone, because a listener hears every server of
/// the process.
/// </summary>
[CollectionDefinition(NAME, DisableParallelization = true)]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit takes a collection definition only from a public class.")]
public sealed class TelemetryGroup
{
	public const string NAME = "SFTP server telemetry";
}
