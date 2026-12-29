// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Channels;

/// <summary>
/// The size of a terminal window.
/// </summary>
/// <param name="Columns">The width in characters; 0 when not given.</param>
/// <param name="Rows">The height in characters; 0 when not given.</param>
/// <param name="PixelWidth">The width in pixels; 0 when not given.</param>
/// <param name="PixelHeight">The height in pixels; 0 when not given.</param>
/// <remarks>
/// <para>
/// A zero is ignored, and a size in characters that is not zero overrides the pixels.
/// </para>
/// <para>
/// Specification: RFC 4254 sections 6.2 and 6.7.
/// </para>
/// </remarks>
public readonly record struct SshTerminalSize(uint Columns, uint Rows, uint PixelWidth = 0, uint PixelHeight = 0);
