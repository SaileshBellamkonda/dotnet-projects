// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Linux;

public sealed partial class LinuxVerbTests
{
	// A driver of another owner that serves another platform name but names the file-transfer platform of the Linux driver.
	private sealed class LinuxLikeDriver : DeviceDriver
	{
		public LinuxLikeDriver()
			: base(OtherPlatform("linux_edge"))
		{
		}
	}

	// A command set of the same name as the one of the package but of another type, as a host would add to replace it.
	private sealed class ForeignCommandSet : FileTransferCommandSet
	{
		public override string Name => "linux";

		public override FileHashAlgorithm HashAlgorithm => FileHashAlgorithm.Sha256;

		public override string? DefaultFileSystem => null;

		public override void ValidateFileSystem(string fileSystem) => throw new NotSupportedException();

		public override void ValidateRemotePath(string remotePath) => throw new NotSupportedException();

		public override RemoteLocation Split(string remotePath) => throw new NotSupportedException();

		public override string Join(string fileSystem, string path) => throw new NotSupportedException();

		public override Task<string> DetectFileSystemAsync(DeviceSession session, CancellationToken cancellationToken) => throw new NotSupportedException();

		public override Task<bool> FileExistsAsync(DeviceSession session, string fullPath, CancellationToken cancellationToken) => throw new NotSupportedException();

		public override Task<long> GetFileSizeAsync(DeviceSession session, string fullPath, CancellationToken cancellationToken) => throw new NotSupportedException();

		public override Task<long> GetFreeSpaceAsync(DeviceSession session, string fileSystem, string fullPath, CancellationToken cancellationToken) => throw new NotSupportedException();

		public override Task<string> GetRemoteHashAsync(DeviceSession session, string fullPath, CancellationToken cancellationToken) => throw new NotSupportedException();
	}
}
