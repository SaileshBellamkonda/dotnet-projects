// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Files;

/// <summary>The format of an archive.</summary>
public enum FileArchiveFormat
{
	/// <summary>A zip archive.</summary>
	Zip,

	/// <summary>A tar archive.</summary>
	Tar,

	/// <summary>A tar archive compressed with gzip.</summary>
	TarGz,

	/// <summary>One file compressed with gzip.</summary>
	GZip,
}
