// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.WinNative.Enums;

/// <summary>
/// Represents NTSTATUS codes returned by the Windows NT kernel for system call results and error reporting.
/// </summary>
/// <remarks>
/// <para>
/// Defines status codes used by the Windows NT kernel and subsystems to communicate operation outcomes.
/// Codes are grouped by category: Success (0x00000000), Informational (0x40000000), Warning (0x80000000), and Error (0xC0000000+).
/// </para>
/// <para>
/// Uses <see langword="uint"/> as underlying type to match native NTSTATUS representation.
/// Multiple enum values may share the same underlying value for compatibility and aliasing.
/// </para>
/// </remarks>
[SuppressMessage("Design", "CA1028:Enum Storage should be Int32", Justification = "Enum storage type is intentionally UInt32 to match native NTSTATUS definitions and interop requirements.")]
[SuppressMessage("Design", "CA1069:Enums values should not be duplicated", Justification = "Duplicate values are required to accurately represent NTSTATUS aliases as defined by Windows API.")]
[SuppressMessage("Roslynator", "RCS1234:Duplicate enum value", Justification = "Duplicate values are intentional for NTSTATUS compatibility and Windows API mapping.")]
public enum NtStatus : uint
{
	/// <summary>The operation completed successfully.</summary>
	Success = 0x00000000,
	/// <summary>The caller specified WaitAny for WaitType and one of the dispatcher objects in the Object array has been set to the signaled state.</summary>
	Wait0 = 0x00000000,
	/// <summary>The caller specified WaitAny for WaitType and one of the dispatcher objects in the Object array has been set to the signaled state.</summary>
	Wait1 = 0x00000001,
	/// <summary>The caller specified WaitAny for WaitType and one of the dispatcher objects in the Object array has been set to the signaled state.</summary>
	Wait2 = 0x00000002,
	/// <summary>The caller specified WaitAny for WaitType and one of the dispatcher objects in the Object array has been set to the signaled state.</summary>
	Wait3 = 0x00000003,
	/// <summary>The caller specified WaitAny for WaitType and one of the dispatcher objects in the Object array has been set to the signaled state.</summary>
	Wait63 = 0x0000003f,
	/// <summary>The caller attempted to wait for a mutex that has been abandoned.</summary>
	Abandoned = 0x00000080,
	/// <summary>The caller attempted to wait for a mutex that has been abandoned.</summary>
	AbandonedWait0 = 0x00000080,
	/// <summary>The caller attempted to wait for a mutex that has been abandoned.</summary>
	AbandonedWait1 = 0x00000081,
	/// <summary>The caller attempted to wait for a mutex that has been abandoned.</summary>
	AbandonedWait2 = 0x00000082,
	/// <summary>The caller attempted to wait for a mutex that has been abandoned.</summary>
	AbandonedWait3 = 0x00000083,
	/// <summary>The caller attempted to wait for a mutex that has been abandoned.</summary>
	AbandonedWait63 = 0x000000bf,
	/// <summary>A user-mode APC was delivered before the given Interval expired.</summary>
	UserApc = 0x000000c0,
	/// <summary>A kernel-mode APC was delivered during the wait, which the kernel silently resumes without exposing this status to the caller.</summary>
	KernelApc = 0x00000100,
	/// <summary>The wait or delay completed because the thread was alerted.</summary>
	Alerted = 0x00000101,
	/// <summary>The specified wait interval elapsed before the operation completed.</summary>
	Timeout = 0x00000102,
	/// <summary>The requested operation is still pending completion.</summary>
	Pending = 0x00000103,
	/// <summary>The object name resolved to a symbolic link, so the Object Manager must reparse the path.</summary>
	Reparse = 0x00000104,
	/// <summary>More entries are available than were returned by this enumeration call.</summary>
	MoreEntries = 0x00000105,
	/// <summary>Not all of the referenced privileges or groups were assigned to the caller.</summary>
	NotAllAssigned = 0x00000106,
	/// <summary>Some of the specified names or identifiers could not be translated.</summary>
	SomeNotMapped = 0x00000107,
	/// <summary>An open or create operation completed while an opportunistic lock break was underway.</summary>
	OpLockBreakInProgress = 0x00000108,
	/// <summary>A new volume was mounted by a file system.</summary>
	VolumeMounted = 0x00000109,
	/// <summary>A previously aborted registry transaction commit for this subtree has now completed successfully.</summary>
	RxActCommitted = 0x0000010a,
	/// <summary>A directory change notification completed because the handle that requested it was closed.</summary>
	NotifyCleanup = 0x0000010b,
	/// <summary>The directory change notification could not be returned in the caller's buffer, so the caller must enumerate the directory to find the changes.</summary>
	NotifyEnumDir = 0x0000010c,
	/// <summary>No system quota limits are specifically set for the specified account.</summary>
	NoQuotasForAccount = 0x0000010d,
	/// <summary>The connection attempt to the remote server over the primary transport failed, though a secondary transport connection succeeded.</summary>
	PrimaryTransportConnectFailed = 0x0000010e,
	/// <summary>The page fault was resolved from a transition page without requiring disk I/O.</summary>
	PageFaultTransition = 0x00000110,
	/// <summary>The page fault was resolved by supplying a newly zeroed page.</summary>
	PageFaultDemandZero = 0x00000111,
	/// <summary>The page fault was resolved by copying a shared page marked copy-on-write.</summary>
	PageFaultCopyOnWrite = 0x00000112,
	/// <summary>The page fault occurred on a guard page, and a guard-page exception should be raised.</summary>
	PageFaultGuardPage = 0x00000113,
	/// <summary>The page fault was resolved by reading the page in from a paging file.</summary>
	PageFaultPagingFile = 0x00000114,
	/// <summary>A crash dump image already exists in the paging file from a previous system failure.</summary>
	CrashDump = 0x00000116,
	/// <summary>The create request encountered a symbolic link, so the Object Manager must reparse the name.</summary>
	ReparseObject = 0x00000118,
	/// <summary>The process being terminated has no threads left to terminate.</summary>
	NothingToTerminate = 0x00000122,
	/// <summary>The specified process is not part of a job object.</summary>
	ProcessNotInJob = 0x00000123,
	/// <summary>The specified process is part of a job object.</summary>
	ProcessInJob = 0x00000124,
	/// <summary>The current process is a clone of another process.</summary>
	ProcessCloned = 0x00000129,
	/// <summary>The file is locked, and all of its current users have only read access.</summary>
	FileLockedWithOnlyReaders = 0x0000012a,
	/// <summary>The file is locked, and at least one of its current users has write access.</summary>
	FileLockedWithWriters = 0x0000012b,

	// Informational
	/// <summary>Denotes the base informational-severity result with no specific facility or code.</summary>
	Informational = 0x40000000,
	/// <summary>An attempt to create an object failed because an object with that name already exists.</summary>
	ObjectNameExists = 0x40000000,
	/// <summary>A thread was terminated while suspended, so it was resumed before termination could proceed.</summary>
	ThreadWasSuspended = 0x40000001,
	/// <summary>An attempt to set the working set minimum or maximum specified a value outside the allowable range.</summary>
	WorkingSetLimitRange = 0x40000002,
	/// <summary>An image file could not be mapped at its preferred base address and had to be relocated.</summary>
	ImageNotAtBase = 0x40000003,
	/// <summary>A registry hive was successfully recovered from a damaged file using a log or an alternate copy.</summary>
	RegistryRecovered = 0x40000009,

	// Warning
	/// <summary>Denotes the base warning-severity result with no specific facility or code.</summary>
	Warning = 0x80000000,
	/// <summary>A guard page at the end of a data structure such as a stack was accessed, raising a guard-page exception.</summary>
	GuardPageViolation = 0x80000001,
	/// <summary>A load or store instruction accessed data at an address that was not properly aligned for its type.</summary>
	DatatypeMisalignment = 0x80000002,
	/// <summary>A breakpoint was reached during execution.</summary>
	Breakpoint = 0x80000003,
	/// <summary>A single-step or trace operation has just completed.</summary>
	SingleStep = 0x80000004,
	/// <summary>The returned data was too large to fit into the specified buffer and was truncated.</summary>
	BufferOverflow = 0x80000005,
	/// <summary>No more files matching the file specification could be found.</summary>
	NoMoreFiles = 0x80000006,
	/// <summary>One or more handles to objects were automatically closed as a result of the requested operation.</summary>
	HandlesClosed = 0x8000000a,
	/// <summary>Only part of the requested bytes could be copied because of a protection conflict.</summary>
	PartialCopy = 0x8000000d,
	/// <summary>The device is currently busy and cannot service the request.</summary>
	DeviceBusy = 0x80000011,
	/// <summary>The specified extended attribute name contains at least one illegal character.</summary>
	InvalidEaName = 0x80000013,
	/// <summary>The supplied extended attribute list is inconsistent.</summary>
	EaListInconsistent = 0x80000014,
	/// <summary>No more entries are available from the enumeration operation.</summary>
	NoMoreEntries = 0x8000001a,
	/// <summary>A long jump was executed, transferring control out of the current call stack.</summary>
	LongJump = 0x80000026,
	/// <summary>The application is running executable code from a module that may be insecure because a more secure alternative module is available.</summary>
	DllMightBeInsecure = 0x8000002b,

	// Error
	/// <summary>Represents a generic, unspecified error condition with no further detail.</summary>
	Error = 0xc0000000,
	/// <summary>The requested operation was unsuccessful.</summary>
	Unsuccessful = 0xc0000001,
	/// <summary>The requested operation is not implemented.</summary>
	NotImplemented = 0xc0000002,
	/// <summary>The specified information class is not valid for the specified object.</summary>
	InvalidInfoClass = 0xc0000003,
	/// <summary>The specified information record length does not match the length required for the specified information class.</summary>
	InfoLengthMismatch = 0xc0000004,
	/// <summary>The thread tried to read from or write to a virtual address it does not have access to.</summary>
	AccessViolation = 0xc0000005,
	/// <summary>A page of memory required by an instruction could not be loaded because of an I/O error.</summary>
	InPageError = 0xc0000006,
	/// <summary>The page file quota for the process has been exceeded.</summary>
	PagefileQuota = 0xc0000007,
	/// <summary>An invalid handle was specified.</summary>
	InvalidHandle = 0xc0000008,
	/// <summary>An invalid initial stack was specified when creating a thread.</summary>
	BadInitialStack = 0xc0000009,
	/// <summary>An invalid initial start address was specified when creating a thread.</summary>
	BadInitialPc = 0xc000000a,
	/// <summary>An invalid client ID (process or thread identifier) was specified.</summary>
	InvalidCid = 0xc000000b,
	/// <summary>An attempt was made to cancel or reset a timer's associated APC from a thread other than the one that originally set it.</summary>
	TimerNotCancelled = 0xc000000c,
	/// <summary>An invalid parameter was passed to a service or function.</summary>
	InvalidParameter = 0xc000000d,
	/// <summary>A device that does not exist was specified.</summary>
	NoSuchDevice = 0xc000000e,
	/// <summary>The specified file does not exist.</summary>
	NoSuchFile = 0xc000000f,
	/// <summary>The specified request is not a valid operation for the target device.</summary>
	InvalidDeviceRequest = 0xc0000010,
	/// <summary>The end of the file has been reached and no more data is available.</summary>
	EndOfFile = 0xc0000011,
	/// <summary>The inserted volume does not match the one expected for the requested operation.</summary>
	WrongVolume = 0xc0000012,
	/// <summary>There is no media present in the specified drive.</summary>
	NoMediaInDevice = 0xc0000013,
	/// <summary>There is not enough virtual memory or paging file quota available to complete the operation.</summary>
	NoMemory = 0xc0000017,
	/// <summary>The specified address range is not a mapped view of a section.</summary>
	NotMappedView = 0xc0000019,
	/// <summary>The specified region of virtual memory could not be freed.</summary>
	UnableToFreeVm = 0xc000001a,
	/// <summary>The specified section object could not be deleted because it is still in use.</summary>
	UnableToDeleteSection = 0xc000001b,
	/// <summary>The thread attempted to execute an illegal instruction.</summary>
	IllegalInstruction = 0xc000001d,
	/// <summary>An attempt was made to commit a range of memory that is already committed.</summary>
	AlreadyCommitted = 0xc0000021,
	/// <summary>The caller requested access to an object but was not granted the requested access rights.</summary>
	AccessDenied = 0xc0000022,
	/// <summary>The supplied buffer is too small to hold the requested data, so nothing was written to it.</summary>
	BufferTooSmall = 0xc0000023,
	/// <summary>There is a mismatch between the type of object required by the operation and the type specified.</summary>
	ObjectTypeMismatch = 0xc0000024,
	/// <summary>An attempt was made to continue execution after a noncontinuable exception occurred.</summary>
	NonContinuableException = 0xc0000025,
	/// <summary>An invalid or misaligned stack was encountered during an unwind operation.</summary>
	BadStack = 0xc0000028,
	/// <summary>An attempt was made to unlock a region of memory that was not locked.</summary>
	NotLocked = 0xc000002a,
	/// <summary>An attempt was made to access or modify a region of memory that has not been committed.</summary>
	NotCommitted = 0xc000002d,
	/// <summary>An invalid combination of parameters was specified.</summary>
	InvalidParameterMix = 0xc0000030,
	/// <summary>The specified object name is invalid.</summary>
	ObjectNameInvalid = 0xc0000033,
	/// <summary>The specified object name could not be found.</summary>
	ObjectNameNotFound = 0xc0000034,
	/// <summary>An object with the specified name already exists.</summary>
	ObjectNameCollision = 0xc0000035,
	/// <summary>A component of the specified object path was not a directory object.</summary>
	ObjectPathInvalid = 0xc0000039,
	/// <summary>The specified object path does not exist.</summary>
	ObjectPathNotFound = 0xc000003a,
	/// <summary>The syntax of the specified object path is invalid.</summary>
	ObjectPathSyntaxBad = 0xc000003b,
	/// <summary>A data overrun error occurred while transferring data.</summary>
	DataOverrun = 0xc000003c,
	/// <summary>A data late error occurred while transferring data.</summary>
	DataLate = 0xc000003d,
	/// <summary>An error occurred while reading or writing data.</summary>
	DataError = 0xc000003e,
	/// <summary>A cyclic redundancy check (CRC) checksum error was detected in the data.</summary>
	CrcError = 0xc000003f,
	/// <summary>The specified section is too large to map the requested file.</summary>
	SectionTooBig = 0xc0000040,
	/// <summary>A connection request to the specified port was refused.</summary>
	PortConnectionRefused = 0xc0000041,
	/// <summary>An invalid port handle was specified.</summary>
	InvalidPortHandle = 0xc0000042,
	/// <summary>The file could not be opened because another process has it open with incompatible sharing access.</summary>
	SharingViolation = 0xc0000043,
	/// <summary>Insufficient quota is available to complete the requested operation.</summary>
	QuotaExceeded = 0xc0000044,
	/// <summary>The specified page protection value is not valid.</summary>
	InvalidPageProtection = 0xc0000045,
	/// <summary>An attempt was made to release a mutex by a thread that does not own it.</summary>
	MutantNotOwned = 0xc0000046,
	/// <summary>An attempt was made to release a semaphore in a way that would exceed its maximum count.</summary>
	SemaphoreLimitExceeded = 0xc0000047,
	/// <summary>An attempt was made to set a debug, exception, or completion port that has already been set.</summary>
	PortAlreadySet = 0xc0000048,
	/// <summary>An attempt was made to query image information on a section that does not map an executable image.</summary>
	SectionNotImage = 0xc0000049,
	/// <summary>An attempt was made to suspend a thread whose suspend count was already at its maximum.</summary>
	SuspendCountExceeded = 0xc000004a,
	/// <summary>An attempt was made to access a thread that has begun terminating.</summary>
	ThreadIsTerminating = 0xc000004b,
	/// <summary>An invalid working-set limit was specified, such as a minimum greater than the maximum.</summary>
	BadWorkingSetLimit = 0xc000004c,
	/// <summary>A section could not be created because it is incompatible with another section already mapping the same file.</summary>
	IncompatibleFileMap = 0xc000004d,
	/// <summary>A view's requested protection is incompatible with the protection of the section's initial view.</summary>
	SectionProtection = 0xc000004e,
	/// <summary>The underlying file system does not support extended attributes.</summary>
	EasNotSupported = 0xc000004f,
	/// <summary>The extended attribute list is too large to be processed.</summary>
	EaTooLarge = 0xc0000050,
	/// <summary>The specified extended attribute does not exist.</summary>
	NonExistentEaEntry = 0xc0000051,
	/// <summary>The specified file does not contain any extended attributes.</summary>
	NoEasOnFile = 0xc0000052,
	/// <summary>The extended attribute list is inconsistent or corrupted.</summary>
	EaCorruptError = 0xc0000053,
	/// <summary>The requested read or write operation conflicts with an existing file lock.</summary>
	FileLockConflict = 0xc0000054,
	/// <summary>The requested file lock could not be granted because of other existing locks.</summary>
	LockNotGranted = 0xc0000055,
	/// <summary>A non-close operation was requested on a file object that has a pending delete.</summary>
	DeletePending = 0xc0000056,
	/// <summary>The target file does not support the requested file system control function.</summary>
	CtlFileNotSupported = 0xc0000057,
	/// <summary>An unknown revision number was specified for a security descriptor component.</summary>
	UnknownRevision = 0xc0000058,
	/// <summary>Two revision levels of a security descriptor component are incompatible.</summary>
	RevisionMismatch = 0xc0000059,
	/// <summary>The specified security identifier may not be assigned as the owner of this object.</summary>
	InvalidOwner = 0xc000005a,
	/// <summary>The specified security identifier may not be assigned as the primary group of this object.</summary>
	InvalidPrimaryGroup = 0xc000005b,
	/// <summary>The calling thread attempted to use an impersonation token while not impersonating a client.</summary>
	NoImpersonationToken = 0xc000005c,
	/// <summary>A mandatory group may not be disabled.</summary>
	CantDisableMandatory = 0xc000005d,
	/// <summary>No logon servers are currently available to service the logon request.</summary>
	NoLogonServers = 0xc000005e,
	/// <summary>The specified logon session does not exist.</summary>
	NoSuchLogonSession = 0xc000005f,
	/// <summary>The specified privilege does not exist.</summary>
	NoSuchPrivilege = 0xc0000060,
	/// <summary>The client does not hold the privilege required for the requested operation.</summary>
	PrivilegeNotHeld = 0xc0000061,
	/// <summary>The specified account name is not properly formed.</summary>
	InvalidAccountName = 0xc0000062,
	/// <summary>The specified user account already exists.</summary>
	UserExists = 0xc0000063,
	/// <summary>The specified user account does not exist.</summary>
	NoSuchUser = 0xc0000064,
	/// <summary>The specified group already exists.</summary>
	GroupExists = 0xc0000065,
	/// <summary>The specified group does not exist.</summary>
	NoSuchGroup = 0xc0000066,
	/// <summary>The specified user account is already a member of the specified group.</summary>
	MemberInGroup = 0xc0000067,
	/// <summary>The specified user account is not a member of the specified group.</summary>
	MemberNotInGroup = 0xc0000068,
	/// <summary>The operation was denied because it would leave no administrator account able to log on.</summary>
	LastAdmin = 0xc0000069,
	/// <summary>The current password supplied for a password change is incorrect.</summary>
	WrongPassword = 0xc000006a,
	/// <summary>The new password supplied for a password change contains characters that are not allowed.</summary>
	IllFormedPassword = 0xc000006b,
	/// <summary>The requested password change violates a configured password policy.</summary>
	PasswordRestriction = 0xc000006c,
	/// <summary>The logon attempt failed because of an incorrect user name or authentication information.</summary>
	LogonFailure = 0xc000006d,
	/// <summary>The user name and authentication information are valid, but an account restriction prevented logon.</summary>
	AccountRestriction = 0xc000006e,
	/// <summary>The user account may not be logged on to at the current time because of a time-of-day restriction.</summary>
	InvalidLogonHours = 0xc000006f,
	/// <summary>The user account may not be logged on to from the requesting workstation.</summary>
	InvalidWorkstation = 0xc0000070,
	/// <summary>The user account's password has expired.</summary>
	PasswordExpired = 0xc0000071,
	/// <summary>The referenced account is disabled and cannot be logged on to.</summary>
	AccountDisabled = 0xc0000072,
	/// <summary>None of the specified names or identifiers could be translated.</summary>
	NoneMapped = 0xc0000073,
	/// <summary>The requested number of locally unique identifiers cannot be allocated in a single request.</summary>
	TooManyLuidsRequested = 0xc0000074,
	/// <summary>There are no more locally unique identifiers available for allocation.</summary>
	LuidsExhausted = 0xc0000075,
	/// <summary>The subauthority value in the specified security identifier is invalid.</summary>
	InvalidSubAuthority = 0xc0000076,
	/// <summary>The specified access control list is not valid.</summary>
	InvalidAcl = 0xc0000077,
	/// <summary>The specified security identifier is not valid.</summary>
	InvalidSid = 0xc0000078,
	/// <summary>The specified security descriptor is not valid.</summary>
	InvalidSecurityDescr = 0xc0000079,
	/// <summary>The specified procedure could not be found in the specified library.</summary>
	ProcedureNotFound = 0xc000007a,
	/// <summary>The specified image file does not have a valid format and cannot be loaded.</summary>
	InvalidImageFormat = 0xc000007b,
	/// <summary>An operation requiring an impersonation token was attempted, but the calling thread has none.</summary>
	NoToken = 0xc000007c,
	/// <summary>The inherited access control list or entry could not be built.</summary>
	BadInheritanceAcl = 0xc000007d,
	/// <summary>The specified byte range of the file is not locked.</summary>
	RangeNotLocked = 0xc000007e,
	/// <summary>The disk is full.</summary>
	DiskFull = 0xc000007f,
	/// <summary>The GUID allocation server is currently disabled.</summary>
	ServerDisabled = 0xc0000080,
	/// <summary>The GUID allocation server is currently enabled.</summary>
	ServerNotDisabled = 0xc0000081,
	/// <summary>Too many GUIDs were requested from the allocation server in a single request.</summary>
	TooManyGuidsRequested = 0xc0000082,
	/// <summary>No more GUIDs could be allocated because the identifier authority has been exhausted.</summary>
	GuidsExhausted = 0xc0000083,
	/// <summary>The specified value is not valid for an identifier authority.</summary>
	InvalidIdAuthority = 0xc0000084,
	/// <summary>There are no more authority agents available to expand the identifier authority.</summary>
	AgentsExhausted = 0xc0000085,
	/// <summary>The specified volume label contains characters that are not valid.</summary>
	InvalidVolumeLabel = 0xc0000086,
	/// <summary>The specified section could not be extended.</summary>
	SectionNotExtended = 0xc0000087,
	/// <summary>The specified section does not map a data file.</summary>
	NotMappedData = 0xc0000088,
	/// <summary>The specified image file does not contain the requested resource data.</summary>
	ResourceDataNotFound = 0xc0000089,
	/// <summary>The specified resource type could not be found in the image file.</summary>
	ResourceTypeNotFound = 0xc000008a,
	/// <summary>The specified resource name could not be found in the image file.</summary>
	ResourceNameNotFound = 0xc000008b,
	/// <summary>An array index used in the operation is outside the bounds of the array.</summary>
	ArrayBoundsExceeded = 0xc000008c,
	/// <summary>A floating-point operation was attempted with a denormal operand.</summary>
	FloatDenormalOperand = 0xc000008d,
	/// <summary>A floating-point operation attempted to divide by zero.</summary>
	FloatDivideByZero = 0xc000008e,
	/// <summary>A floating-point operation produced a result that cannot be represented exactly.</summary>
	FloatInexactResult = 0xc000008f,
	/// <summary>An invalid floating-point operation was attempted.</summary>
	FloatInvalidOperation = 0xc0000090,
	/// <summary>A floating-point operation resulted in an overflow.</summary>
	FloatOverflow = 0xc0000091,
	/// <summary>A floating-point operation caused an overflow or underflow of the floating-point register stack.</summary>
	FloatStackCheck = 0xc0000092,
	/// <summary>A floating-point operation resulted in an underflow.</summary>
	FloatUnderflow = 0xc0000093,
	/// <summary>An integer operation attempted to divide by zero.</summary>
	IntegerDivideByZero = 0xc0000094,
	/// <summary>An integer operation resulted in an overflow.</summary>
	IntegerOverflow = 0xc0000095,
	/// <summary>The thread attempted to execute an instruction that is not allowed at its current privilege level.</summary>
	PrivilegedInstruction = 0xc0000096,
	/// <summary>An attempt was made to install more paging files than the system supports.</summary>
	TooManyPagingFiles = 0xc0000097,
	/// <summary>The volume for a file has been externally altered so that the open file is no longer valid.</summary>
	FileInvalid = 0xc0000098,
	/// <summary>The maximum number of instances of the named pipe has been reached.</summary>
	InstanceNotAvailable = 0xc00000ab,
	/// <summary>No instance of the named pipe is available in the listening state.</summary>
	PipeNotAvailable = 0xc00000ac,
	/// <summary>The named pipe is not in the connected or closing state.</summary>
	InvalidPipeState = 0xc00000ad,
	/// <summary>The specified pipe is set to complete operations and cannot be changed to queue operations because I/O operations are already queued on it.</summary>
	PipeBusy = 0xc00000ae,
	/// <summary>The specified handle is not open to the server end of the named pipe.</summary>
	IllegalFunction = 0xc00000af,
	/// <summary>The specified named pipe is in the disconnected state.</summary>
	PipeDisconnected = 0xc00000b0,
	/// <summary>The specified named pipe is in the closing state.</summary>
	PipeClosing = 0xc00000b1,
	/// <summary>The specified named pipe is in the connected state.</summary>
	PipeConnected = 0xc00000b2,
	/// <summary>The specified named pipe is in the listening state.</summary>
	PipeListening = 0xc00000b3,
	/// <summary>The specified named pipe is not in message mode.</summary>
	InvalidReadMode = 0xc00000b4,
	/// <summary>The specified I/O operation did not complete before the time-out period expired.</summary>
	IoTimeout = 0xc00000b5,
	/// <summary>The specified file has been closed by another process.</summary>
	FileForcedClosed = 0xc00000b6,
	/// <summary>Profiling has not been started.</summary>
	ProfilingNotStarted = 0xc00000b7,
	/// <summary>Profiling has not been stopped.</summary>
	ProfilingNotStopped = 0xc00000b8,
	/// <summary>The target file of a rename request is located on a different device than the source file.</summary>
	NotSameDevice = 0xc00000d4,
	/// <summary>The specified file has been renamed and therefore cannot be modified.</summary>
	FileRenamed = 0xc00000d5,
	/// <summary>The operation cannot continue without blocking for I/O.</summary>
	CantWait = 0xc00000d8,
	/// <summary>A read operation was attempted on an empty pipe.</summary>
	PipeEmpty = 0xc00000d9,
	/// <summary>A thread attempted to terminate itself by default and it was the last thread in the current process.</summary>
	CantTerminateSelf = 0xc00000db,
	/// <summary>An internal error occurred.</summary>
	InternalError = 0xc00000e5,
	/// <summary>An invalid parameter was passed to a service or function as the first argument.</summary>
	InvalidParameter1 = 0xc00000ef,
	/// <summary>An invalid parameter was passed to a service or function as the second argument.</summary>
	InvalidParameter2 = 0xc00000f0,
	/// <summary>An invalid parameter was passed to a service or function as the third argument.</summary>
	InvalidParameter3 = 0xc00000f1,
	/// <summary>An invalid parameter was passed to a service or function as the fourth argument.</summary>
	InvalidParameter4 = 0xc00000f2,
	/// <summary>An invalid parameter was passed to a service or function as the fifth argument.</summary>
	InvalidParameter5 = 0xc00000f3,
	/// <summary>An invalid parameter was passed to a service or function as the sixth argument.</summary>
	InvalidParameter6 = 0xc00000f4,
	/// <summary>An invalid parameter was passed to a service or function as the seventh argument.</summary>
	InvalidParameter7 = 0xc00000f5,
	/// <summary>An invalid parameter was passed to a service or function as the eighth argument.</summary>
	InvalidParameter8 = 0xc00000f6,
	/// <summary>An invalid parameter was passed to a service or function as the ninth argument.</summary>
	InvalidParameter9 = 0xc00000f7,
	/// <summary>An invalid parameter was passed to a service or function as the tenth argument.</summary>
	InvalidParameter10 = 0xc00000f8,
	/// <summary>An invalid parameter was passed to a service or function as the eleventh argument.</summary>
	InvalidParameter11 = 0xc00000f9,
	/// <summary>An invalid parameter was passed to a service or function as the twelfth argument.</summary>
	InvalidParameter12 = 0xc00000fa,
	/// <summary>An attempt was made to map a file with the maximum size specified as zero and the file itself is of size zero.</summary>
	MappedFileSizeZero = 0xc000011e,
	/// <summary>Too many files are open on a remote server, an error only ever returned by a redirector connecting to a remote drive.</summary>
	TooManyOpenedFiles = 0xc000011f,
	/// <summary>The I/O request was canceled.</summary>
	Cancelled = 0xc0000120,
	/// <summary>An attempt was made to remove a file or directory that cannot be deleted.</summary>
	CannotDelete = 0xc0000121,
	/// <summary>The specified remote computer name is syntactically invalid.</summary>
	InvalidComputerName = 0xc0000122,
	/// <summary>An I/O request other than close was performed on a file after it was deleted, which occurs when the request did not complete before the last handle was closed.</summary>
	FileDeleted = 0xc0000123,
	/// <summary>The operation was attempted on a built-in special SAM account, which is incompatible with such accounts; for example, built-in accounts cannot be deleted.</summary>
	SpecialAccount = 0xc0000124,
	/// <summary>The requested operation cannot be performed on the specified group because it is a built-in special group.</summary>
	SpecialGroup = 0xc0000125,
	/// <summary>The requested operation cannot be performed on the specified user because it is a built-in special user.</summary>
	SpecialUser = 0xc0000126,
	/// <summary>A member cannot be removed from a group because the group is currently that member's primary group.</summary>
	MembersPrimaryGroup = 0xc0000127,
	/// <summary>An I/O request other than close or another special-case operation was attempted on a file object that had already been closed.</summary>
	FileClosed = 0xc0000128,
	/// <summary>A process has too many threads to perform the requested action, such as assigning a primary token, which is only allowed when the process has zero or one threads.</summary>
	TooManyThreads = 0xc0000129,
	/// <summary>An operation was attempted on a thread within a specific process, but the specified thread does not belong to that process.</summary>
	ThreadNotInProcess = 0xc000012a,
	/// <summary>An attempt was made to use a token as a primary token, but the token is already the primary token of another process.</summary>
	TokenAlreadyInUse = 0xc000012b,
	/// <summary>The page file quota was exceeded.</summary>
	PagefileQuotaExceeded = 0xc000012c,
	/// <summary>The system is low on virtual memory because the paging file is too small to satisfy the current commit charge.</summary>
	CommitmentLimit = 0xc000012d,
	/// <summary>The specified image file does not have the correct format because it appears to be in LE format.</summary>
	InvalidImageLeFormat = 0xc000012e,
	/// <summary>The specified image file does not have the correct format because it lacks an initial MZ signature.</summary>
	InvalidImageNotMz = 0xc000012f,
	/// <summary>The specified image file does not have the correct format because it lacks a proper e_lfarlc entry in the MZ header.</summary>
	InvalidImageProtect = 0xc0000130,
	/// <summary>The specified image file does not have the correct format because it appears to be a 16-bit Windows image.</summary>
	InvalidImageWin16 = 0xc0000131,
	/// <summary>The Netlogon service cannot start because another Netlogon service running in the domain conflicts with the specified role.</summary>
	LogonServer = 0xc0000132,
	/// <summary>The time at the primary domain controller differs from the time at the backup domain controller or member server by too large an amount.</summary>
	DifferenceAtDc = 0xc0000133,
	/// <summary>The SAM database on a domain controller is significantly out of synchronization with the copy on another domain controller and requires a full synchronization.</summary>
	SynchronizationRequired = 0xc0000134,
	/// <summary>The application failed to start because a required dynamic-link library could not be found.</summary>
	DllNotFound = 0xc0000135,
	/// <summary>The I/O permissions for the process could not be changed.</summary>
	IoPrivilegeFailed = 0xc0000137,
	/// <summary>The specified ordinal could not be located in the dynamic-link library.</summary>
	OrdinalNotFound = 0xc0000138,
	/// <summary>The specified procedure entry point could not be located in the dynamic-link library.</summary>
	EntryPointNotFound = 0xc0000139,
	/// <summary>The application terminated as a result of a CTRL+C.</summary>
	ControlCExit = 0xc000013a,
	/// <summary>An attempt to remove a process's debug port was made, but no port was associated with the process.</summary>
	PortNotSet = 0xc0000353,
	/// <summary>An operation on a debug port failed because the port is in the process of being deleted.</summary>
	DebuggerInactive = 0xc0000354,
	/// <summary>A callback requested to bypass native code.</summary>
	CallbackBypass = 0xc0000503,
	/// <summary>The ALPC port is closed.</summary>
	PortClosed = 0xc0000700,
	/// <summary>The requested ALPC message is no longer available.</summary>
	MessageLost = 0xc0000701,
	/// <summary>The supplied ALPC message is invalid.</summary>
	InvalidMessage = 0xc0000702,
	/// <summary>The ALPC message has been canceled.</summary>
	RequestCancelled = 0xc0000703,
	/// <summary>An invalid recursive dispatch was attempted.</summary>
	RecursiveDispatch = 0xc0000704,
	/// <summary>No receive buffer was supplied for a synchronous ALPC request.</summary>
	LpcReceiveBufferExpected = 0xc0000705,
	/// <summary>The ALPC connection port is being used in an invalid context.</summary>
	LpcInvalidConnectionUsage = 0xc0000706,
	/// <summary>The ALPC port does not accept new request messages.</summary>
	LpcRequestsNotAllowed = 0xc0000707,
	/// <summary>The requested resource is already in use.</summary>
	ResourceInUse = 0xc0000708,
	/// <summary>The target process, or the target thread's containing process, is a protected process.</summary>
	ProcessIsProtected = 0xc0000712,
	/// <summary>The operation could not be completed because the volume is dirty and must be checked for consistency.</summary>
	VolumeDirty = 0xc0000806,
	/// <summary>The file is checked out or locked for editing by another user.</summary>
	FileCheckedOut = 0xc0000901,
	/// <summary>The file must be checked out before changes to it can be saved.</summary>
	CheckOutRequired = 0xc0000902,
	/// <summary>The file type being saved or retrieved has been blocked.</summary>
	BadFileType = 0xc0000903,
	/// <summary>The file size exceeds the allowed limit and cannot be saved.</summary>
	FileTooLarge = 0xc0000904,
	/// <summary>Access was denied because the user must first browse to the site and log in before opening files at this location.</summary>
	FormsAuthRequired = 0xc0000905,
	/// <summary>The operation did not complete because the file contains a virus or other potentially unwanted software.</summary>
	VirusInfected = 0xc0000906,
	/// <summary>The file contained a virus or potentially unwanted software and has been removed from this location because the file cannot be disinfected.</summary>
	VirusDeleted = 0xc0000907,
	/// <summary>The function attempted to use a name that is reserved for use by another transaction.</summary>
	TransactionalConflict = 0xc0190001,
	/// <summary>The transaction handle associated with this operation is not valid.</summary>
	InvalidTransaction = 0xc0190002,
	/// <summary>The requested operation was made in the context of a transaction that is no longer active.</summary>
	TransactionNotActive = 0xc0190003,
	/// <summary>The transaction manager failed to initialize successfully, so transacted operations are not supported.</summary>
	TmInitializationFailed = 0xc0190004,
	/// <summary>Transaction support within the specified resource manager is not started or was shut down due to an error.</summary>
	RmNotActive = 0xc0190005,
	/// <summary>The resource manager's metadata has been corrupted, so the resource manager will not function.</summary>
	RmMetadataCorrupt = 0xc0190006,
	/// <summary>The resource manager attempted to prepare a transaction that it has not successfully joined.</summary>
	TransactionNotJoined = 0xc0190007,
	/// <summary>The specified directory does not contain a file system resource manager.</summary>
	DirectoryNotRm = 0xc0190008,
	/// <summary>The log could not be set to the requested size.</summary>
	CouldNotResizeLog = 0xc0190009,
	/// <summary>The remote server or share does not support transacted file operations.</summary>
	TransactionsUnsupportedRemote = 0xc019000a,
	/// <summary>The requested log size for the file system resource manager is invalid.</summary>
	LogResizeInvalidSize = 0xc019000b,
	/// <summary>The remote server sent a mismatched version number or file ID for a file opened with transactions.</summary>
	RemoteFileVersionMismatch = 0xc019000c,
	/// <summary>The resource manager tried to register a protocol that already exists.</summary>
	CrmProtocolAlreadyExists = 0xc019000f,
	/// <summary>The attempt to propagate the transaction failed.</summary>
	TransactionPropagationFailed = 0xc0190010,
	/// <summary>The requested propagation protocol was not registered as a CRM.</summary>
	CrmProtocolNotFound = 0xc0190011,
	/// <summary>The transaction object already has a superior enlistment, and only a single superior enlistment is allowed.</summary>
	TransactionSuperiorExists = 0xc0190012,
	/// <summary>The requested operation is not valid on the transaction object in its current state.</summary>
	TransactionRequestNotValid = 0xc0190013,
	/// <summary>The caller invoked a response API, but the transaction manager had not issued a corresponding request, so no response was expected.</summary>
	TransactionNotRequested = 0xc0190014,
	/// <summary>It is too late to perform the requested operation because the transaction has already been aborted.</summary>
	TransactionAlreadyAborted = 0xc0190015,
	/// <summary>It is too late to perform the requested operation because the transaction has already been committed.</summary>
	TransactionAlreadyCommitted = 0xc0190016,
	/// <summary>The buffer passed to the transaction push or pull operation is not in a valid format.</summary>
	TransactionInvalidMarshallBuffer = 0xc0190017,
	/// <summary>The current transaction context associated with the thread is not a valid handle to a transaction object.</summary>
	CurrentTransactionNotValid = 0xc0190018,
	/// <summary>An attempt to grow the transactional resource manager's log failed, and the failure was recorded in the event log.</summary>
	LogGrowthFailed = 0xc0190019,
	/// <summary>The file, stream, or link corresponding to the handle has been deleted by a transaction savepoint rollback.</summary>
	ObjectNoLongerExists = 0xc0190021,
	/// <summary>The specified file miniversion was not found for this transacted file open.</summary>
	StreamMiniversionNotFound = 0xc0190022,
	/// <summary>The specified file miniversion was found but has been invalidated, most likely by a transaction savepoint rollback.</summary>
	StreamMiniversionNotValid = 0xc0190023,
	/// <summary>A miniversion may only be opened in the context of the transaction that created it.</summary>
	MiniversionInaccessibleFromSpecifiedTransaction = 0xc0190024,
	/// <summary>It is not possible to open a miniversion with modify access.</summary>
	CantOpenMiniversionWithModifyIntent = 0xc0190025,
	/// <summary>It is not possible to create any more miniversions for this stream.</summary>
	CantCreateMoreStreamMiniversions = 0xc0190026,
	/// <summary>The handle was invalidated by a transaction, most likely due to a memory mapping or open handle that persisted when the transaction ended or rolled back to a savepoint.</summary>
	HandleNoLongerValid = 0xc0190028,
	/// <summary>There is no transaction metadata on the file.</summary>
	NoTxfMetadata = 0xc0190029,
	/// <summary>The transactional resource manager's log data is corrupt.</summary>
	LogCorruptionDetected = 0xc0190030,
	/// <summary>The file cannot be recovered because a handle is still open on it.</summary>
	CantRecoverWithHandleOpen = 0xc0190031,
	/// <summary>The transaction outcome is unavailable because the resource manager responsible for it has disconnected.</summary>
	RmDisconnected = 0xc0190032,
	/// <summary>The request was rejected because the enlistment in question is not a superior enlistment.</summary>
	EnlistmentNotSuperior = 0xc0190033,
	/// <summary>The transactional resource manager is already consistent, so recovery is not needed.</summary>
	RecoveryNotNeeded = 0xc0190034,
	/// <summary>The transactional resource manager has already been started.</summary>
	RmAlreadyStarted = 0xc0190035,
	/// <summary>The file cannot be opened transactionally because its identity depends on the outcome of an unresolved transaction.</summary>
	FileIdentityNotPersistent = 0xc0190036,
	/// <summary>The operation cannot be performed because another transaction depends on this property remaining unchanged.</summary>
	CantBreakTransactionalDependency = 0xc0190037,
	/// <summary>The operation would involve a single file spanning two transactional resource managers and is therefore not allowed.</summary>
	CantCrossRmBoundary = 0xc0190038,
	/// <summary>The $Txf directory must be empty for this operation to succeed.</summary>
	TxfDirNotEmpty = 0xc0190039,
	/// <summary>The operation would leave a transactional resource manager in an inconsistent state and is therefore not allowed.</summary>
	IndoubtTransactionsExist = 0xc019003a,
	/// <summary>The operation could not be completed because the transaction manager does not have a log.</summary>
	TmVolatile = 0xc019003b,
	/// <summary>A rollback could not be scheduled because a previously scheduled rollback has already executed or been queued for execution.</summary>
	RollbackTimerExpired = 0xc019003c,
	/// <summary>The transactional metadata attribute on the file or directory is corrupt and unreadable.</summary>
	TxfAttributeCorrupt = 0xc019003d,
	/// <summary>The encryption operation could not be completed because a transaction is active.</summary>
	EfsNotAllowedInTransaction = 0xc019003e,
	/// <summary>This object is not allowed to be opened in a transaction.</summary>
	TransactionalOpenNotAllowed = 0xc019003f,
	/// <summary>Memory-mapping a remote file within a transaction is not supported.</summary>
	TransactedMappingUnsupportedRemote = 0xc0190040,
	/// <summary>Transaction metadata is already present on this file and cannot be superseded.</summary>
	TxfMetadataAlreadyPresent = 0xc0190041,
	/// <summary>A transaction scope could not be entered because the scope handler has not been initialized.</summary>
	TransactionScopeCallbacksNotSet = 0xc0190042,
	/// <summary>Promotion was required to allow the resource manager to enlist, but the transaction was set to disallow it.</summary>
	TransactionRequiredPromotion = 0xc0190043,
	/// <summary>This file is open for modification in an unresolved transaction and may be opened for execute only by a transacted reader.</summary>
	CannotExecuteFileInTransaction = 0xc0190044,
	/// <summary>The request to thaw frozen transactions was ignored because transactions had not previously been frozen.</summary>
	TransactionsNotFrozen = 0xc0190045,

	/// <summary>The sentinel value marking the upper bound of the NTSTATUS code space rather than a real status code.</summary>
	MaximumNtStatus = 0xffffffff
}
