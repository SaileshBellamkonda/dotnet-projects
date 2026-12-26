// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Cryptography;

namespace GoldBull.Ssh.Server.Accounts.Linux;

/// <summary>One PAM handle: the conversation about one user with one service.</summary>
/// <remarks>
/// <para>
/// The functions are those of pam(3), pam_start(3), pam_authenticate(3), pam_acct_mgmt(3), pam_setcred(3),
/// pam_open_session(3), pam_get_item(3), pam_set_item(3), pam_getenvlist(3), initgroups(3) and umask(2); the constants and structures are those of
/// security/_pam_types.h, and the conversation is that of pam_conv(3). A handle is used by one thread at a time.
/// </para>
/// <para>
/// The library is <c>libpam.so.0</c> of the system, which this code calls and does not distribute. Linux-PAM is under a
/// BSD 3-clause license or the GPL, at the choice of who uses it.
/// </para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
[SupportedOSPlatform("linux")]
internal sealed unsafe partial class SshLinuxPamSession : IDisposable
{
	private const string LIBRARY = "libpam.so.0";

	private const int SUCCESS = 0;
	private const int SYSTEM_ERR = 4;
	private const int BUF_ERR = 5;
	private const int AUTH_ERR = 7;
	private const int CONV_ERR = 19;
	private const int USER_ITEM = 2;
	private const int RHOST_ITEM = 4;
	private const int SILENT = 0x8000;
	private const int DISALLOW_NULL_AUTHTOK = 0x0001;
	private const int ESTABLISH_CRED = 0x0002;
	private const int DELETE_CRED = 0x0004;
	private const int PROMPT_ECHO_OFF = 1;
	private const int ERROR_MSG = 3;
	private const int TEXT_INFO = 4;
	private const int MOST_MESSAGES = 32;

	// 022 in octal (umask(2)).
	private const uint MASK = 0x12;

	private readonly Secret* _secret;
	private nint _handle;
	private int _status;
	private bool _credentials;

	private SshLinuxPamSession(string userName, Secret* secret, nint handle)
	{
		UserName = userName;
		_secret = secret;
		_handle = handle;
	}

	/// <summary>Gets the name the handle was made for.</summary>
	public string UserName { get; }

	/// <summary>Gets whether the session of the user is open.</summary>
	public bool Opened { get; private set; }

	/// <summary>Begins a conversation with a service about a user (pam_start(3)).</summary>
	/// <param name="service">The service, whose file has to exist.</param>
	/// <param name="userName">The user.</param>
	/// <param name="remoteHost">The client's address, or an empty text for none.</param>
	/// <returns>The handle.</returns>
	/// <exception cref="IOException">Thrown when the library does not start.</exception>
	public static SshLinuxPamSession Start(string service, string userName, string remoteHost)
	{
		Secret* secret = (Secret*)NativeMemory.AllocZeroed((nuint)sizeof(Secret));
		Conversation conversation = new() { Function = &Converse, Data = secret };
		int result = PamStart(service, userName, in conversation, out nint handle);

		if (result != SUCCESS)
		{
			NativeMemory.Free(secret);

			throw new IOException($"PAM does not start: result {result}.");
		}

		SshLinuxPamSession session = new(userName, secret, handle);

		if (remoteHost.Length > 0)
		{
			nint host = Marshal.StringToCoTaskMemUTF8(remoteHost);

			try
			{
				// The library keeps its own copy of the item (pam_set_item(3)).
				_ = PamSetItem(handle, RHOST_ITEM, host);
			}
			finally
			{
				Marshal.FreeCoTaskMem(host);
			}
		}

		return session;
	}

	/// <summary>Checks a password (pam_authenticate(3)). An empty one of the account is not taken.</summary>
	/// <param name="password">The password in UTF-8, which the caller clears.</param>
	/// <returns>The PAM result.</returns>
	public int Authenticate(ReadOnlySpan<byte> password)
	{
		// A C string ends at a zero byte, which would cut the password.
		if (password.Contains((byte)0))
		{
			return _status = AUTH_ERR;
		}

		byte* copy = (byte*)NativeMemory.Alloc((nuint)password.Length + 1);

		try
		{
			password.CopyTo(new Span<byte>(copy, password.Length));
			copy[password.Length] = 0;
			_secret->Password = copy;
			_secret->Length = password.Length;
			_secret->Asked = 0;

			return _status = PamAuthenticate(_handle, DISALLOW_NULL_AUTHTOK | SILENT);
		}
		finally
		{
			_secret->Password = null;
			_secret->Length = 0;
			CryptographicOperations.ZeroMemory(new Span<byte>(copy, password.Length + 1));
			NativeMemory.Free(copy);
		}
	}

	/// <summary>Checks that the account may log in now (pam_acct_mgmt(3)).</summary>
	/// <returns>The PAM result.</returns>
	public int CheckAccount() => _status = PamAccount(_handle, DISALLOW_NULL_AUTHTOK | SILENT);

	/// <summary>Gets the user the modules settled on, which they may change (pam_get_item(3), PAM_USER).</summary>
	/// <returns>The name, or <see langword="null"/> when there is none.</returns>
	public string? CurrentUser() =>
		PamGetItem(_handle, USER_ITEM, out nint item) == SUCCESS ? Marshal.PtrToStringUTF8(item) : null;

	/// <summary>Gets the user id the session was opened for.</summary>
	/// <value><see langword="null"/> before <see cref="Open"/>.</value>
	public string? UserId { get; private set; }

	/// <summary>Gets the primary group the session was opened with.</summary>
	public uint Group { get; private set; }

	/// <summary>Takes the groups of the user, its credentials and opens its session.</summary>
	/// <param name="group">The primary group of the user.</param>
	/// <param name="userId">The user id of the user.</param>
	/// <returns>The PAM result; a session is open only for 0.</returns>
	public int Open(uint group, string userId)
	{
		// What the session starts with, whatever the server runs with; a module such as pam_umask may still change it.
		_ = SetMask(MASK);

		if (InitializeGroups(UserName, group) != 0)
		{
			return _status = SYSTEM_ERR;
		}

		_status = PamSetCredentials(_handle, ESTABLISH_CRED | SILENT);

		if (_status != SUCCESS)
		{
			return _status;
		}

		_credentials = true;
		_status = PamOpenSession(_handle, SILENT);
		Opened = _status == SUCCESS;
		UserId = Opened ? userId : null;
		Group = group;

		return _status;
	}

	/// <summary>Gets the variables the modules set for the session (pam_getenvlist(3)).</summary>
	/// <returns>Each name and value.</returns>
	public Dictionary<string, string> Environment()
	{
		Dictionary<string, string> variables = new(StringComparer.Ordinal);
		nint* list = PamEnvironment(_handle);

		if (list == null)
		{
			return variables;
		}

		// The list and each text are the caller's to free (pam_getenvlist(3)).
		for (nint* entry = list; *entry != 0; entry++)
		{
			string text = Marshal.PtrToStringUTF8(*entry) ?? "";

			if (text.IndexOf('=', StringComparison.Ordinal) is int equals and > 0)
			{
				variables[text[..equals]] = text[(equals + 1)..];
			}

			NativeMemory.Free((void*)*entry);
		}

		NativeMemory.Free(list);

		return variables;
	}

	/// <summary>Closes the session, deletes the credentials and ends the handle.</summary>
	public void Dispose()
	{
		if (_handle == 0)
		{
			return;
		}

		if (Opened)
		{
			_status = PamCloseSession(_handle, SILENT);
			Opened = false;
		}

		if (_credentials)
		{
			_status = PamSetCredentials(_handle, DELETE_CRED | SILENT);
			_credentials = false;
		}

		_ = PamEnd(_handle, _status);
		_handle = 0;
		NativeMemory.Free(_secret);
	}

	// Answers one prompt for a secret with the password. A second prompt, as of a further factor, gets nothing: the
	// password is not given to a module that asks for something else. The responses are allocated with the C allocator,
	// since the library frees them (pam_conv(3)).
	[UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
	private static int Converse(int count, Message** messages, Response** responses, void* data)
	{
		if (count is < 1 or > MOST_MESSAGES || messages == null || responses == null || data == null)
		{
			return CONV_ERR;
		}

		Secret* secret = (Secret*)data;
		Response* answers = null;

		try
		{
			answers = (Response*)NativeMemory.AllocZeroed((nuint)count, (nuint)sizeof(Response));

			for (int i = 0; i < count; i++)
			{
				int style = messages[i]->Style;

				if (style is ERROR_MSG or TEXT_INFO)
				{
					continue;
				}

				if (style != PROMPT_ECHO_OFF || secret->Password == null || secret->Asked++ != 0)
				{
					Discard(answers, count);

					return CONV_ERR;
				}

				byte* text = (byte*)NativeMemory.Alloc((nuint)secret->Length + 1);
				Buffer.MemoryCopy(secret->Password, text, secret->Length + 1, secret->Length + 1);
				answers[i].Text = text;
			}

			*responses = answers;

			return SUCCESS;
		}
		catch (OutOfMemoryException)
		{
			// No exception may leave a function that native code calls.
			Discard(answers, count);

			return BUF_ERR;
		}
	}

	private static void Discard(Response* answers, int count)
	{
		if (answers == null)
		{
			return;
		}

		for (int i = 0; i < count; i++)
		{
			if (answers[i].Text != null)
			{
				int length = MemoryMarshal.CreateReadOnlySpanFromNullTerminated(answers[i].Text).Length;
				CryptographicOperations.ZeroMemory(new Span<byte>(answers[i].Text, length));
				NativeMemory.Free(answers[i].Text);
			}
		}

		NativeMemory.Free(answers);
	}

	[LibraryImport(LIBRARY, EntryPoint = "pam_start", StringMarshalling = StringMarshalling.Utf8)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	private static partial int PamStart(string service, string user, in Conversation conversation, out nint handle);

	[LibraryImport(LIBRARY, EntryPoint = "pam_end")]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	private static partial int PamEnd(nint handle, int status);

	[LibraryImport(LIBRARY, EntryPoint = "pam_authenticate")]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	private static partial int PamAuthenticate(nint handle, int flags);

	[LibraryImport(LIBRARY, EntryPoint = "pam_acct_mgmt")]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	private static partial int PamAccount(nint handle, int flags);

	[LibraryImport(LIBRARY, EntryPoint = "pam_setcred")]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	private static partial int PamSetCredentials(nint handle, int flags);

	[LibraryImport(LIBRARY, EntryPoint = "pam_open_session")]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	private static partial int PamOpenSession(nint handle, int flags);

	[LibraryImport(LIBRARY, EntryPoint = "pam_close_session")]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	private static partial int PamCloseSession(nint handle, int flags);

	[LibraryImport(LIBRARY, EntryPoint = "pam_set_item")]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	private static partial int PamSetItem(nint handle, int type, nint item);

	[LibraryImport(LIBRARY, EntryPoint = "pam_get_item")]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	private static partial int PamGetItem(nint handle, int type, out nint item);

	[LibraryImport(LIBRARY, EntryPoint = "pam_getenvlist")]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	private static partial nint* PamEnvironment(nint handle);

	[LibraryImport("libc", EntryPoint = "umask")]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	private static partial uint SetMask(uint mask);

	[LibraryImport("libc", EntryPoint = "initgroups", StringMarshalling = StringMarshalling.Utf8)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	private static partial int InitializeGroups(string user, uint group);

	// struct pam_conv.
	[StructLayout(LayoutKind.Sequential)]
	private struct Conversation
	{
		public delegate* unmanaged[Cdecl]<int, Message**, Response**, void*, int> Function;
		public void* Data;
	}

	// struct pam_message.
	[StructLayout(LayoutKind.Sequential)]
	private struct Message
	{
		public int Style;
		public byte* Text;
	}

	// struct pam_response.
	[StructLayout(LayoutKind.Sequential)]
	private struct Response
	{
		public byte* Text;
		public int Code;
	}

	// What the conversation answers with, in native memory, which the library hands back to it.
	[StructLayout(LayoutKind.Sequential)]
	private struct Secret
	{
		public byte* Password;
		public int Length;
		public int Asked;
	}
}
