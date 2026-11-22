// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.TextExtract.Import.Index;

/// <summary>What a generated legacy index entry must become: the template names, the two patterns and texts the patterns must match.</summary>
/// <param name="Names">The template names, without the <c>.textfsm</c> suffix.</param>
/// <param name="PlatformPattern">The platform pattern of the entry.</param>
/// <param name="PlatformSample">A platform name that the platform pattern matches as a whole.</param>
/// <param name="CommandPattern">The command pattern of the entry, completion groups expanded.</param>
/// <param name="FullCommand">A command typed in full, which the command pattern matches from the start.</param>
/// <param name="MinimalCommand">A command typed as short as the completion groups allow, which the command pattern matches too.</param>
/// <param name="BodyLine">The 0-based index of the entry line among the lines that follow the blank line of the catalog header.</param>
internal sealed record GeneratedIndexEntry(
	IReadOnlyList<string> Names,
	string PlatformPattern,
	string PlatformSample,
	string CommandPattern,
	string FullCommand,
	string MinimalCommand,
	int BodyLine);
