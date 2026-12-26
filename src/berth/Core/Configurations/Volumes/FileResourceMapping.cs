// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Configurations
{
	using System.Diagnostics.CodeAnalysis;
	using System.IO;
	using System.Threading;
	using System.Threading.Tasks;

	/// <inheritdoc cref="IResourceMapping" />
	internal class FileResourceMapping : IResourceMapping
	{
		/// <summary>
		/// Initializes a new instance of the <see cref="FileResourceMapping" /> class.
		/// </summary>
		/// <param name="hostPath">The absolute path of a file to map on the host system.</param>
		/// <param name="containerPath">The absolute path of a file to map in the container.</param>
		/// <param name="uid">The user ID to set for the copied resource.</param>
		/// <param name="gid">The group ID to set for the copied resource.</param>
		/// <param name="fileMode">The POSIX file mode permission.</param>
		public FileResourceMapping(
			string hostPath,
			string containerPath,
			uint uid,
			uint gid,
			UnixFileModes fileMode)
		{
			Type = MountType.Bind;
			Source = hostPath;
			Target = containerPath;
			UserId = uid;
			GroupId = gid;
			FileMode = fileMode;
			AccessMode = AccessMode.ReadOnly;
		}

		/// <inheritdoc />
		public MountType Type { get; }

		/// <inheritdoc />
		public AccessMode AccessMode { get; }

		/// <inheritdoc />
		public string Source { get; }

		/// <inheritdoc />
		public string Target { get; }

		/// <inheritdoc />
		public uint UserId { get; }

		/// <inheritdoc />
		public uint GroupId { get; }

		/// <inheritdoc />
		public UnixFileModes FileMode { get; }

		/// <inheritdoc />
		public Task CreateAsync(CancellationToken ct = default)
		{
			return Task.CompletedTask;
		}

		/// <inheritdoc />
		public Task DeleteAsync(CancellationToken ct = default)
		{
			return Task.CompletedTask;
		}

		/// <inheritdoc />
		[SuppressMessage("Performance", "CA1849:Call async methods when in an async method", Justification = "The file is read before the method returns, as upstream does.")]
		public virtual Task<byte[]> GetAllBytesAsync(CancellationToken ct = default)
		{
			return Task.FromResult(File.ReadAllBytes(Source));
		}
	}
}
