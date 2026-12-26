// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Images
{
	using System.Threading;
	using System.Threading.Tasks;

	/// <summary>
	/// Collects files into one tar archive file.
	/// </summary>
	internal interface ITarArchive
	{
		/// <summary>
		/// Creates a tar archive file.
		/// </summary>
		/// <param name="ct">Cancellation token.</param>
		/// <returns>Task that completes when the tar archive file has been created.</returns>
		Task<string> Tar(CancellationToken ct = default);
	}
}
