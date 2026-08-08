// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.WinNative.Enums;

/// <summary>
/// Specifies memory management commands for use with <see cref="NativeMethods.NtSetSystemInformation"/>.
/// </summary>
/// <remarks>
/// Requires administrative privileges. Improper use may impact system stability.
/// </remarks>
/// <seealso cref="NativeMethods.NtSetSystemInformation"/>
/// <seealso cref="SystemInformationClass.SystemMemoryListInformation"/>
public enum SystemMemoryListCommand
{
	/// <summary>Captures accessed bits for memory pages without resetting them.</summary>
	MemoryCaptureAccessedBits               = 0x0000,

	/// <summary>Captures accessed bits for memory pages and then resets them.</summary>
	MemoryCaptureAndResetAccessedBits       = 0x0001,

	/// <summary>Empties working sets of all processes, forcing pages back to disk.</summary>
	MemoryEmptyWorkingSets                  = 0x0002,

	/// <summary>Flushes modified page list, writing dirty pages to disk.</summary>
	MemoryFlushModifiedList                 = 0x0003,

	/// <summary>Purges standby list, freeing cached pages for immediate reclamation.</summary>
	MemoryPurgeStandbyList                  = 0x0004,

	/// <summary>Purges only low-priority pages from standby list.</summary>
	MemoryPurgeLowPriorityStandbyList       = 0x0005,

	/// <summary>Maximum valid memory command value; used for validation.</summary>
	MemoryCommandMax                        = 0x0006,
}
