// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ftp;

/// <summary>Represents a request to list a folder of an FTPS server.</summary>
/// <param name="Connection">The name of a connection of type <c>ftp</c>.</param>
/// <param name="RemotePath">The folder to list.</param>
/// <param name="Pattern">A pattern with <c>*</c> and <c>?</c> that the names have to match, or <see langword="null"/> for every name.</param>
/// <param name="Recursive">Whether the folders below are listed too. Links are not entered.</param>
/// <param name="MaxEntries">The most entries to return, at most <see cref="FtpStepOptions.MaxListEntries"/>.</param>
public record FtpListRequestV1(
	[ConnectionName("ftp")] string Connection,
	string RemotePath,
	string? Pattern = null,
	bool Recursive = false,
	int? MaxEntries = null) : BaseInput;
