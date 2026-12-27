// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Modules.Sftp;

/// <inheritdoc cref="DockerContainer" />
[PublicAPI]
public sealed class SftpContainer : DockerContainer
{
	/// <summary>
	/// Initializes a new instance of the <see cref="SftpContainer" /> class.
	/// </summary>
	/// <param name="configuration">The container configuration.</param>
	public SftpContainer(SftpConfiguration configuration)
		: base(configuration)
	{
	}
}
