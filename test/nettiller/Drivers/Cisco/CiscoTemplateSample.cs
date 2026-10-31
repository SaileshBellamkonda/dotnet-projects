// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <summary>
/// One real output of a Cisco device, with what the template pack of its platform parses it to and a replacement of the template that parses it.
/// </summary>
/// <param name="Key">The short name of the platform in the tests: <c>ios</c>, <c>xr</c>, <c>nxos</c> or <c>asa</c>.</param>
/// <param name="Platform">The template platform of the pack.</param>
/// <param name="Command">The command whose output <paramref name="Output"/> is.</param>
/// <param name="Output">The output of the command, as a session hands it to the parser: lines that end in a line feed.</param>
/// <param name="Records">The records the pack parses the output to, one list of lines for each record: see <see cref="CiscoTemplateSamples.LinesOf"/> for the form of a line.</param>
/// <param name="TemplateName">The name of the one template of the pack that the catalog selects for the command.</param>
/// <param name="UpdatedContent">A replacement for the template that parses the first lines of the output only.</param>
/// <param name="UpdatedRecords">The records that the replacement parses the output to.</param>
internal sealed record CiscoTemplateSample(
	string Key,
	string Platform,
	string Command,
	string Output,
	IReadOnlyList<IReadOnlyList<string>> Records,
	string TemplateName,
	string UpdatedContent,
	IReadOnlyList<IReadOnlyList<string>> UpdatedRecords);
