#nullable enable

using System;

namespace GoldBull.Berth.Runtimes.Wsl;

/// <summary>
/// A file the WSL distribution is made from.
/// </summary>
/// <param name="Source">Where the publisher serves the file.</param>
/// <param name="Sha256">The SHA-256 of the file, in hexadecimal.</param>
internal sealed record WslArtifact(Uri Source, string Sha256)
{
	/// <summary>
	/// Gets the file name.
	/// </summary>
	/// <value>The last segment of <see cref="Source" />.</value>
	public string FileName => Source.Segments[^1];
}
