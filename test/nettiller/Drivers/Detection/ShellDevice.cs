// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Detection;

/// <summary>
/// What a device prints to a generic session: the text it prints at login, its prompt, and its replies to the two commands that the signatures of the platforms ask.
/// </summary>
/// <param name="Banner">The text printed at login, before the first prompt; empty for a device that prints none.</param>
/// <param name="Prompt">The prompt, including the line break that precedes it.</param>
/// <param name="UnameReply">The reply to <c>uname -a</c>, without the echo of the command and without the prompt.</param>
/// <param name="VersionReply">The reply to <c>show version</c>, without the echo of the command and without the prompt.</param>
internal sealed record ShellDevice(string Banner, string Prompt, string UnameReply, string VersionReply);
