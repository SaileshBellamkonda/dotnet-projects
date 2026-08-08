// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.WinNative.Enums;

/// <summary>
/// Specifies system information classes for use with <see cref="NativeMethods.NtSetSystemInformation"/>.
/// </summary>
/// <remarks>
/// <para>
/// Maps to native SYSTEM_INFORMATION_CLASS in Windows NT kernel. Values may change between Windows versions.
/// </para>
/// <para>
/// Many classes require elevated privileges or may be restricted by security policies.
/// </para>
/// </remarks>
/// <seealso cref="NativeMethods.NtSetSystemInformation"/>
/// <seealso href="https://docs.microsoft.com/en-us/windows/win32/api/winternl/nf-winternl-ntquerysysteminformation">NtQuerySystemInformation Documentation</seealso>
[SuppressMessage("Naming", "CA1711:Identifiers should not have incorrect suffix", Justification = "Required for Windows SDK compatibility; do not rename.")]
[SuppressMessage("Design", "CA1028:Enum storage should be Int32", Justification = "UInt32 required for binary compatibility with Windows SDK.")]
public enum SystemInformationClass : uint
{
	/// <summary>Retrieves basic system information such as processor count, page size, and physical memory.</summary>
	SystemBasicInformation = 0x0000,

	/// <summary>Retrieves processor-specific information including architecture, level, and feature flags.</summary>
	SystemProcessorInformation = 0x0001,

	/// <summary>Retrieves system performance counters including CPU, I/O, and memory usage.</summary>
	SystemPerformanceInformation = 0x0002,

	/// <summary>Retrieves current system time, boot time, and timezone information.</summary>
	SystemTimeOfDayInformation = 0x0003,

	/// <summary>Reserved and not implemented; intended to retrieve the system's DOS device path search information.</summary>
	SystemPathInformation = 0x0004,

	/// <summary>Retrieves information about all processes running on the system.</summary>
	SystemProcessInformation = 0x0005,
	/// <summary>Retrieves the number of system service calls and a per-service invocation count table.</summary>
	SystemCallCountInformation = 0x0006,
	/// <summary>Retrieves counts of installed storage and I/O devices such as floppy, CD-ROM, tape, and serial/parallel ports.</summary>
	SystemDeviceInformation = 0x0007,
	/// <summary>Retrieves per-processor performance counters including idle, kernel, user, and interrupt time.</summary>
	SystemProcessorPerformanceInformation = 0x0008,
	/// <summary>Retrieves or sets the global system debugging and diagnostic flags (NtGlobalFlag).</summary>
	SystemFlagsInformation = 0x0009,
	/// <summary>Reserved and not implemented; intended to retrieve cumulative system call timing statistics.</summary>
	SystemCallTimeInformation = 0x000A,
	/// <summary>Retrieves a list of currently loaded kernel-mode drivers and system modules.</summary>
	SystemModuleInformation = 0x000B,
	/// <summary>Retrieves information about kernel resource (ERESOURCE) locks currently held on the system.</summary>
	SystemLocksInformation = 0x000C,
	/// <summary>Retrieves recorded stack traces from the kernel's pool-tracking stack trace database.</summary>
	SystemStackTraceInformation = 0x000D,
	/// <summary>Reserved and not implemented; intended to retrieve paged pool usage statistics.</summary>
	SystemPagedPoolInformation = 0x000E,
	/// <summary>Reserved and not implemented; intended to retrieve nonpaged pool usage statistics.</summary>
	SystemNonPagedPoolInformation = 0x000F,

	/// <summary>Retrieves information about all handles opened by processes on the system.</summary>
	SystemHandleInformation = 0x0010,
	/// <summary>Retrieves information about kernel object types and the objects instantiated on the system.</summary>
	SystemObjectInformation = 0x0011,
	/// <summary>Retrieves information about each active paging file, including size and current usage.</summary>
	SystemPageFileInformation = 0x0012,
	/// <summary>Retrieves information about the Virtual DOS Machine (VDM) instruction emulation subsystem.</summary>
	SystemVdmInstemulInformation = 0x0013,
	/// <summary>Reserved for internal use in dispatching Virtual DOS Machine BIOS-operation (BOP) callbacks.</summary>
	SystemVdmBopInformation = 0x0014,

	/// <summary>Retrieves file system cache statistics and configuration.</summary>
	SystemFileCacheInformation = 0x0015,
	/// <summary>Retrieves kernel pool memory usage statistics broken down by allocation pool tag.</summary>
	SystemPoolTagInformation = 0x0016,
	/// <summary>Retrieves per-processor hardware interrupt counts and time spent servicing interrupts.</summary>
	SystemInterruptInformation = 0x0017,
	/// <summary>Retrieves or sets kernel deferred procedure call (DPC) queuing and timeout behavior.</summary>
	SystemDpcBehaviorInformation = 0x0018,
	/// <summary>Retrieves extended, detailed system-wide physical memory usage information.</summary>
	SystemFullMemoryInformation = 0x0019,
	/// <summary>Loads a GDI (display or printer) driver into kernel mode on behalf of Win32k.</summary>
	SystemLoadGdiDriverInformation = 0x001A,
	/// <summary>Unloads a previously loaded GDI driver from kernel mode.</summary>
	SystemUnloadGdiDriverInformation = 0x001B,
	/// <summary>Retrieves or sets the system clock's time adjustment value and update interval.</summary>
	SystemTimeAdjustmentInformation = 0x001C,
	/// <summary>Retrieves a categorized summary of system memory usage across kernel and driver allocations.</summary>
	SystemSummaryMemoryInformation = 0x001D,
	/// <summary>Initiates mirroring of physical memory pages between memory ranges for reliability or hot-replace operations.</summary>
	SystemMirrorMemoryInformation = 0x001E,
	/// <summary>Queries or controls event tracing (ETW) performance logger configuration and state.</summary>
	SystemPerformanceTraceInformation = 0x001F,
	/// <summary>Retrieves the system's configured crash dump type and destination settings.</summary>
	SystemCrashDumpInformation = 0x0020,
	/// <summary>Retrieves counts of exceptions dispatched by the kernel since system startup.</summary>
	SystemExceptionInformation = 0x0021,
	/// <summary>Retrieves or sets whether crash dump collection is currently enabled.</summary>
	SystemCrashDumpStateInformation = 0x0022,
	/// <summary>Retrieves whether a kernel debugger is present and actively attached to the system.</summary>
	SystemKernelDebuggerInformation = 0x0023,
	/// <summary>Retrieves statistics on the number of thread context switches performed by the system.</summary>
	SystemContextSwitchInformation = 0x0024,
	/// <summary>Retrieves or sets the paged-pool memory quota limits applied to the registry.</summary>
	SystemRegistryQuotaInformation = 0x0025,
	/// <summary>Loads a driver that extends the kernel's Win32 system service dispatch table.</summary>
	SystemExtendServiceTableInformation = 0x0026,
	/// <summary>Sets the scheduling priority separation (quantum boost) applied between foreground and background applications.</summary>
	SystemPrioritySeperation = 0x0027,
	/// <summary>Adds one or more drivers to the set monitored by Driver Verifier.</summary>
	SystemVerifierAddDriverInformation = 0x0028,
	/// <summary>Removes one or more drivers from the set monitored by Driver Verifier.</summary>
	SystemVerifierRemoveDriverInformation = 0x0029,
	/// <summary>Retrieves per-processor idle-time accounting statistics.</summary>
	SystemProcessorIdleInformation = 0x002A,
	/// <summary>Retrieves information about legacy, non-Plug-and-Play drivers installed on the system.</summary>
	SystemLegacyDriverInformation = 0x002B,
	/// <summary>Retrieves or sets the system's current time zone configuration.</summary>
	SystemCurrentTimeZoneInformation = 0x002C,
	/// <summary>Retrieves usage statistics for the kernel's lookaside list allocators.</summary>
	SystemLookasideInformation = 0x002D,
	/// <summary>Registers an event handle to be signaled when the system clock experiences a time slip.</summary>
	SystemTimeSlipNotification = 0x002E,
	/// <summary>Creates a new terminal services session and its associated kernel session space.</summary>
	SystemSessionCreate = 0x002F,
	/// <summary>Detaches and tears down an existing terminal services session's kernel session space.</summary>
	SystemSessionDetach = 0x0030,
	/// <summary>Retrieves kernel resource information for a specific terminal services session.</summary>
	SystemSessionInformation = 0x0031,
	/// <summary>Retrieves the starting virtual address of the system (kernel-mode) address space range.</summary>
	SystemRangeStartInformation = 0x0032,
	/// <summary>Retrieves or sets Driver Verifier configuration options and accumulated statistics.</summary>
	SystemVerifierInformation = 0x0033,
	/// <summary>Extends Driver Verifier's function thunk table used to intercept monitored driver calls.</summary>
	SystemVerifierThunkExtend = 0x0034,
	/// <summary>Retrieves the list of processes running within a specified terminal services session.</summary>
	SystemSessionProcessInformation = 0x0035,
	/// <summary>Loads a GDI driver into system-wide address space shared across all sessions.</summary>
	SystemLoadGdiDriverInSystemSpace = 0x0036,
	/// <summary>Retrieves the mapping of logical processors to their NUMA nodes.</summary>
	SystemNumaProcessorMap = 0x0037,
	/// <summary>Retrieves or controls Prefetcher trace data and boot/application prefetch configuration.</summary>
	SystemPrefetcherInformation = 0x0038,
	/// <summary>Retrieves extended per-process and per-thread information, adding fields such as disk I/O counters beyond those returned by <see cref="SystemProcessInformation"/>.</summary>
	SystemExtendedProcessInformation = 0x0039,
	/// <summary>Retrieves the recommended byte alignment for per-processor shared data structures, as returned by KeGetRecommendedSharedDataAlignment.</summary>
	SystemRecommendedSharedDataAlignment = 0x003A,
	/// <summary>Retrieves or sets the installed state of the COM+ package on the system.</summary>
	SystemComPlusPackage = 0x003B,
	/// <summary>Retrieves the amount of available physical memory for each NUMA node.</summary>
	SystemNumaAvailableMemory = 0x003C,
	/// <summary>Retrieves per-processor power management information, including current clock speed, maximum clock speed, and idle state.</summary>
	SystemProcessorPowerInformation = 0x003D,
	/// <summary>Retrieves basic system information, such as page size and processor count, for the WOW64 emulated environment.</summary>
	SystemEmulationBasicInformation = 0x003E,
	/// <summary>Retrieves processor architecture and feature information for the WOW64 emulated environment.</summary>
	SystemEmulationProcessorInformation = 0x003F,
	/// <summary>Retrieves an extended list of all open handles on the system, including object addresses and handle attribute flags.</summary>
	SystemExtendedHandleInformation = 0x0040,
	/// <summary>Retrieves the count of file system delayed writes that were lost due to a failure to flush cached data.</summary>
	SystemLostDelayedWriteInformation = 0x0041,
	/// <summary>Retrieves information about large, page-sized-or-bigger pool allocations tracked separately from the standard pool.</summary>
	SystemBigPoolInformation = 0x0042,
	/// <summary>Retrieves per-session pool usage statistics broken down by pool tag.</summary>
	SystemSessionPoolTagInformation = 0x0043,
	/// <summary>Retrieves information about memory-mapped views allocated within a terminal-services session.</summary>
	SystemSessionMappedViewInformation = 0x0044,
	/// <summary>Retrieves or sets information about hotpatches currently applied to code in the running system.</summary>
	SystemHotpatchInformation = 0x0045,
	/// <summary>Retrieves the object-manager security enforcement mode for a specified object type.</summary>
	SystemObjectSecurityMode = 0x0046,
	/// <summary>Registers a kernel-mode handler routine to be invoked by the system watchdog timer.</summary>
	SystemWatchdogTimerHandler = 0x0047,
	/// <summary>Retrieves or sets the current state and countdown of the system watchdog timer.</summary>
	SystemWatchdogTimerInformation = 0x0048,
	/// <summary>Retrieves information describing the relationships between logical processors, such as cores, caches, and NUMA nodes.</summary>
	SystemLogicalProcessorInformation = 0x0049,
	/// <summary>Obsolete class that formerly retrieved shared WOW64 information; no longer implemented.</summary>
	SystemWow64SharedInformationObsolete = 0x004A,
	/// <summary>Registers a kernel-mode callback handler that services firmware table information requests for a provider.</summary>
	SystemRegisterFirmwareTableInformationHandler = 0x004B,
	/// <summary>Retrieves firmware description tables, such as ACPI, SFI, or SMBIOS, from the system firmware.</summary>
	SystemFirmwareTableInformation = 0x004C,
	/// <summary>Retrieves an extended list of loaded kernel-mode modules and drivers with additional per-module details.</summary>
	SystemModuleInformationEx = 0x004D,
	/// <summary>Reserved for retrieving Driver Verifier triage diagnostic information; not implemented.</summary>
	SystemVerifierTriageInformation = 0x004E,
	/// <summary>Retrieves or sets configuration and operational data for the Superfetch (SysMain) memory-prefetching subsystem.</summary>
	SystemSuperfetchInformation = 0x004F,
	/// <summary>Retrieves statistics about the system's physical memory lists or issues commands to manipulate them, such as purging the standby list.</summary>
	SystemMemoryListInformation = 0x0050, // SYSTEM_MEMORY_LIST_INFORMATION
	/// <summary>Retrieves or sets extended file system cache statistics using the same structure as <see cref="SystemFileCacheInformation"/>.</summary>
	SystemFileCacheInformationEx = 0x0051,
	/// <summary>Sets the priority of a thread identified by its client ID rather than a thread handle.</summary>
	SystemThreadPriorityClientIdInformation = 0x0052,
	/// <summary>Retrieves the accumulated idle-state cycle time counters for each processor.</summary>
	SystemProcessorIdleCycleTimeInformation = 0x0053,
	/// <summary>Retrieves information used to cancel a pending Driver Verifier low-resource-simulation fault.</summary>
	SystemVerifierCancellationInformation = 0x0054,
	/// <summary>Reserved for extended per-processor power information; not implemented.</summary>
	SystemProcessorPowerInformationEx = 0x0055,
	/// <summary>Retrieves or configures object reference-count tracing used to diagnose handle and reference leaks.</summary>
	SystemRefTraceInformation = 0x0056,
	/// <summary>Retrieves or sets special pool allocation settings used by Driver Verifier to detect pool memory corruption.</summary>
	SystemSpecialPoolInformation = 0x0057,
	/// <summary>Retrieves the image file name corresponding to a specified process ID.</summary>
	SystemProcessIdInformation = 0x0058,
	/// <summary>Sets the system-wide default error port used to deliver hard-error notifications.</summary>
	SystemErrorPortInformation = 0x0059,
	/// <summary>Retrieves boot environment information, including the boot identifier GUID and firmware type.</summary>
	SystemBootEnvironmentInformation = 0x005A,
	/// <summary>Retrieves information describing the hypervisor present on the system, if any.</summary>
	SystemHypervisorInformation = 0x005B,
	/// <summary>Retrieves or sets extended Driver Verifier statistics and options.</summary>
	SystemVerifierInformationEx = 0x005C,
	/// <summary>Retrieves or sets the system's current time zone information.</summary>
	SystemTimeZoneInformation = 0x005D,
	/// <summary>Sets Image File Execution Options for a specified executable image.</summary>
	SystemImageFileExecutionOptionsInformation = 0x005E,
	/// <summary>Retrieves or requests code-coverage instrumentation data collected from kernel-mode modules.</summary>
	SystemCoverageInformation = 0x005F,
	/// <summary>Retrieves information used to patch prefetch trace data for the boot or application prefetcher.</summary>
	SystemPrefetchPatchInformation = 0x0060,
	/// <summary>Injects a simulated fault used by Driver Verifier's low-resource-simulation testing.</summary>
	SystemVerifierFaultsInformation = 0x0061,
	/// <summary>Retrieves the device path of the system (boot/EFI) partition.</summary>
	SystemSystemPartitionInformation = 0x0062,
	/// <summary>Retrieves the device path of the disk containing the system partition.</summary>
	SystemSystemDiskInformation = 0x0063,
	/// <summary>Retrieves the distribution of time each processor has spent in each performance and idle state.</summary>
	SystemProcessorPerformanceDistribution = 0x0064,
	/// <summary>Retrieves or sets the mapping between ACPI proximity domains and NUMA node numbers.</summary>
	SystemNumaProximityNodeInformation = 0x0065,
	/// <summary>Retrieves or sets the system's dynamic time zone information, including the time zone key name and daylight-saving rule version.</summary>
	SystemDynamicTimeZoneInformation = 0x0066,
	/// <summary>Retrieves the current code integrity policy state, such as whether driver signature enforcement is active.</summary>
	SystemCodeIntegrityInformation = 0x0067,
	/// <summary>Applies a processor microcode update to the installed CPUs.</summary>
	SystemProcessorMicrocodeUpdateInformation = 0x0068,
	/// <summary>Retrieves the processor brand string identifying the CPU model.</summary>
	SystemProcessorBrandString = 0x0069,
	/// <summary>Retrieves or sets an array of virtual address space usage entries describing system regions such as paged pool and page tables.</summary>
	SystemVirtualAddressInformation = 0x006A,
	/// <summary>Retrieves extended logical processor relationship information, including cache, NUMA node, and processor group layout, for a specified relationship type.</summary>
	SystemLogicalProcessorAndGroupInformation = 0x006B,
	/// <summary>Retrieves per-processor cycle-time counters for a specified processor group.</summary>
	SystemProcessorCycleTimeInformation = 0x006C,
	/// <summary>Retrieves or sets Store Manager information describing the memory manager's compressed store.</summary>
	SystemStoreInformation = 0x006D,
	/// <summary>Appends a string value to an existing registry value as part of an internal kernel operation.</summary>
	SystemRegistryAppendString = 0x006E,
	/// <summary>Sets the sampling interval used for Application Impact Telemetry (AIT) performance profiling.</summary>
	SystemAitSamplingValue = 0x006F,
	/// <summary>Retrieves information indicating whether the system booted from a virtual hard disk (VHD) image.</summary>
	SystemVhdBootInformation = 0x0070,
	/// <summary>Retrieves or sets CPU rate quota limits enforced on processes by the system.</summary>
	SystemCpuQuotaInformation = 0x0071,
	/// <summary>Retrieves basic system information using native, non-WOW64-translated field sizes.</summary>
	SystemNativeBasicInformation = 0x0072,
	/// <summary>Retrieves or sets timeout values used when the kernel communicates with the session manager's error port.</summary>
	SystemErrorPortTimeouts = 0x0073,
	/// <summary>Retrieves statistics about low-priority I/O operations issued on the system.</summary>
	SystemLowPriorityIoInformation = 0x0074,
	/// <summary>Retrieves entropy data gathered during system boot for seeding the random number generator.</summary>
	SystemBootEntropyInformation = 0x0075,
	/// <summary>Retrieves aggregate Driver Verifier counters, such as pool allocation and rule-violation statistics.</summary>
	SystemVerifierCountersInformation = 0x0076,
	/// <summary>Retrieves or sets extended file-cache information describing the paged pool working set.</summary>
	SystemPagedPoolInformationEx = 0x0077,
	/// <summary>Retrieves or sets extended file-cache information describing the system page table entry (PTE) working set.</summary>
	SystemSystemPtesInformationEx = 0x0078,
	/// <summary>Retrieves the relative distance between a specified NUMA node and all other nodes on the system.</summary>
	SystemNodeDistanceInformation = 0x0079,
	/// <summary>Retrieves auditing results recorded by the hardware abstraction layer while parsing ACPI tables.</summary>
	SystemAcpiAuditInformation = 0x007A,
	/// <summary>Retrieves a minimal set of memory performance counters, such as available and committed page counts.</summary>
	SystemBasicPerformanceInformation = 0x007B,
	/// <summary>Retrieves the capabilities of the system's high-resolution performance counter, such as whether it is invariant across processors.</summary>
	SystemQueryPerformanceCounterInformation = 0x007C,
	/// <summary>Retrieves big pool memory allocations attributed to a specific terminal server session.</summary>
	SystemSessionBigPoolInformation = 0x007D,
	/// <summary>Retrieves or sets boot-time graphics display state used by the OS loader and boot progress UI.</summary>
	SystemBootGraphicsInformation = 0x007E,
	/// <summary>Retrieves or sets configuration for the background scan that scrubs correctable hardware errors from physical memory.</summary>
	SystemScrubPhysicalMemoryInformation = 0x007F,
	/// <summary>Retrieves the list of physical page frame numbers the system has marked as bad due to hardware memory errors.</summary>
	SystemBadPageInformation = 0x0080,
	/// <summary>Retrieves or sets the control area used to configure hardware processor performance profiling.</summary>
	SystemProcessorProfileControlArea = 0x0081,
	/// <summary>Combines identical physical memory pages across the system to reduce overall memory usage.</summary>
	SystemCombinePhysicalMemoryInformation = 0x0082,
	/// <summary>Retrieves or sets whether interrupt arrival timing is used as an entropy source for the random number generator.</summary>
	SystemEntropyInterruptTimingInformation = 0x0083,
	/// <summary>Retrieves or sets system-wide console subsystem configuration.</summary>
	SystemConsoleInformation = 0x0084,
	/// <summary>Retrieves the location and size of a platform binary image supplied by firmware, such as a Windows Platform Binary Table payload.</summary>
	SystemPlatformBinaryInformation = 0x0085,
	/// <summary>Retrieves or sets system throttle notification policy; the Windows 8 development name for the class later shipped as SystemPolicyInformation.</summary>
	SystemThrottleNotificationInformation = 0x0086,
	/// <summary>Retrieves the number of logical processors exposed to the system by the hypervisor.</summary>
	SystemHypervisorProcessorCountInformation = 0x0087,
	/// <summary>Retrieves device-specific configuration data reported by the platform firmware.</summary>
	SystemDeviceDataInformation = 0x0088,
	/// <summary>Enumerates the set of available device-specific configuration data entries reported by the platform firmware.</summary>
	SystemDeviceDataEnumerationInformation = 0x0089,
	/// <summary>Retrieves the physical memory topology of the system, including memory chunk and NUMA node layout.</summary>
	SystemMemoryTopologyInformation = 0x008A,
	/// <summary>Retrieves information about the system's physical memory channels and populated DIMM slots.</summary>
	SystemMemoryChannelInformation = 0x008B,
	/// <summary>Retrieves the boot logo bitmap displayed during system startup.</summary>
	SystemBootLogoInformation = 0x008C,
	/// <summary>Retrieves extended per-processor performance information for a specified processor group.</summary>
	SystemProcessorPerformanceInformationEx = 0x008D,
	/// <summary>Reserved and unused placeholder slot in the enumeration; does not correspond to an implemented information class.</summary>
	SystemSpare0 = 0x008E,
	/// <summary>Retrieves the Secure Boot policy currently enforced by the system.</summary>
	SystemSecureBootPolicyInformation = 0x008F,
	/// <summary>Retrieves extended information about configured page files, including current and peak usage.</summary>
	SystemPageFileInformationEx = 0x0090,
	/// <summary>Retrieves whether Secure Boot is enabled and identifies the firmware type of the system.</summary>
	SystemSecureBootInformation = 0x0091,
	/// <summary>Retrieves or sets the raw, unprocessed interrupt timing samples used as entropy source input.</summary>
	SystemEntropyInterruptTimingRawInformation = 0x0092,
	/// <summary>Retrieves information about the EFI launcher used to boot a Windows To Go portable workspace.</summary>
	SystemPortableWorkspaceEfiLauncherInformation = 0x0093,
	/// <summary>Retrieves extended per-process and per-thread information, including full image path names, requiring administrative privilege.</summary>
	SystemFullProcessInformation = 0x0094,

	/// <summary>Maximum valid system information class value; used for validation.</summary>
	MaxSystemInfoClass = 0x0095
}
