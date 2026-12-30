// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

namespace GoldBull.NetTiller.Core.Files;

/// <summary>Takes a right on a file or a directory from the current user through a deny entry, which Dispose removes.</summary>
[SupportedOSPlatform("windows")]
internal sealed class DeniedAccess : IDisposable
{
	private readonly Action _restore;

	private DeniedAccess(Action restore) => _restore = restore;

	public static DeniedAccess ToDirectory(string path, FileSystemRights rights)
	{
		DirectoryInfo directory = new(path);
		DirectorySecurity security = directory.GetAccessControl();
		FileSystemAccessRule rule = Deny(rights);
		security.AddAccessRule(rule);
		directory.SetAccessControl(security);
		return new DeniedAccess(() =>
		{
			security.RemoveAccessRuleSpecific(rule);
			directory.SetAccessControl(security);
		});
	}

	public static DeniedAccess ToFile(string path, FileSystemRights rights)
	{
		FileInfo file = new(path);
		FileSecurity security = file.GetAccessControl();
		FileSystemAccessRule rule = Deny(rights);
		security.AddAccessRule(rule);
		file.SetAccessControl(security);
		return new DeniedAccess(() =>
		{
			security.RemoveAccessRuleSpecific(rule);
			file.SetAccessControl(security);
		});
	}

	public void Dispose() => _restore();

	private static FileSystemAccessRule Deny(FileSystemRights rights)
	{
		using WindowsIdentity identity = WindowsIdentity.GetCurrent();
		return new FileSystemAccessRule(identity.User!, rights, AccessControlType.Deny);
	}
}
