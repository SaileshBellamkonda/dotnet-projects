// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract;

/// <summary>
/// The value that a fired rule captured for one field it references.
/// </summary>
/// <param name="Field">The name of the field.</param>
/// <param name="Text">
/// The captured text; <see langword="null"/> when the group of the field did not take part in the match. This is the capture, not the
/// cell: the placeholder of a <c>collect</c> field is not shown here.
/// </param>
/// <remarks>
/// <para>
/// The text is device text and must be handled like the input.
/// </para>
/// </remarks>
/// <seealso cref="ExtractTraceRule"/>
public readonly record struct ExtractTraceCapture(string Field, string? Text);
