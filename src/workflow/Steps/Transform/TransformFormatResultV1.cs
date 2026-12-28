// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Transform;

/// <summary>The result of <c>Transform/Format</c> and <c>Transform/Convert</c>.</summary>
/// <param name="Text">The written text, or <see langword="null"/> when it went to a file.</param>
/// <param name="LocalPath">The full path of the written file, or <see langword="null"/> when the text is returned.</param>
/// <param name="ByteCount">The size of the text in UTF-8 bytes.</param>
public sealed record TransformFormatResultV1(string? Text, string? LocalPath, long ByteCount) : BaseResult;
