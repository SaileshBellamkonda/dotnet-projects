// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Drivers;

/// <summary>
/// What a flow read after it wrote one line: everything that arrived, and the part of it that is the device's reply.
/// </summary>
/// <param name="Text">Everything that arrived, in order: the echo, the reply, and the prompt that ended the read.</param>
/// <param name="Reply">The reply alone: the text between the echo and the prompt, which is what a verdict is drawn from.</param>
/// <param name="Matched">The pattern that ended the read, or <see langword="null"/> when it ended without one.</param>
internal readonly record struct LineReply(string Text, string Reply, ReadPattern? Matched);
