// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.TestDoubles;

/// <summary>
/// One piece of scripted device output and how long after the triggering write it becomes readable.
/// </summary>
/// <param name="Text">The raw text the device sends.</param>
/// <param name="Delay">The fake time between the triggering write and the moment the text becomes readable.</param>
public sealed record ScriptChunk(string Text, TimeSpan Delay = default);
