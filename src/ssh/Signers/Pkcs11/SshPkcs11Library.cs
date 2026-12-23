// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;

namespace GoldBull.Ssh.Signers.Pkcs11;

/// <summary>
/// The functions of a loaded module that a signer needs. It stays loaded and initialized while anything holds it.
/// </summary>
/// <remarks>
/// <para>
/// The functions are reached through the list <c>C_GetFunctionList</c> gives, so nothing is bound by name. A
/// <c>CK_ULONG</c> is the platform's <c>unsigned long</c>. Structures are laid out with their members next to each other
/// or aligned, as <see cref="SshPkcs11NativeModuleLoader.PackedStructures"/> says.
/// </para>
/// <para>
/// Specification: <see href="https://docs.oasis-open.org/pkcs11/pkcs11-base/v2.40/pkcs11-base-v2.40.html">OASIS PKCS#11
/// Base v2.40</see>, sections 2, 3 and 5.
/// </para>
/// </remarks>
internal sealed unsafe class SshPkcs11Library
{
	private const ulong OK = 0;
	private const ulong ATTRIBUTE_SENSITIVE = 0x11;
	private const ulong ATTRIBUTE_TYPE_INVALID = 0x12;
	private const ulong USER_ALREADY_LOGGED_IN = 0x100;
	private const ulong NOT_INITIALIZED = 0x190;
	private const ulong ALREADY_INITIALIZED = 0x191;
	private const ulong OS_LOCKING_OK = 2;
	private const ulong SERIAL_SESSION = 4;
	private const ulong TOKEN_INITIALIZED = 0x400;
	private const ulong USER = 1;
	private const int MAXIMUM_SLOTS = 1024;
	private const int MAXIMUM_ATTRIBUTE_LENGTH = 16384;
	private const int MAXIMUM_SIGNATURE_LENGTH = 8192;
	private const int TOKEN_INFO_SIZE = 512;
	private const int TOKEN_LABEL_LENGTH = 32;

	// Where the flags are in CK_TOKEN_INFO: after the label, maker, model and serial number.
	private const int TOKEN_FLAGS_OFFSET = 96;

	// The place of each function in CK_FUNCTION_LIST, which starts with the two bytes of its version.
	private const int INITIALIZE = 0;
	private const int FINALIZE = 1;
	private const int GET_SLOT_LIST = 4;
	private const int GET_TOKEN_INFO = 6;
	private const int OPEN_SESSION = 12;
	private const int CLOSE_SESSION = 13;
	private const int LOGIN = 18;
	private const int GET_ATTRIBUTE_VALUE = 24;
	private const int FIND_OBJECTS_INIT = 26;
	private const int FIND_OBJECTS = 27;
	private const int FIND_OBJECTS_FINAL = 28;
	private const int SIGN_INIT = 42;
	private const int SIGN = 43;

	private readonly nint _functions;
	private readonly bool _packed;
	private readonly Lock _gate;
	private readonly Action _unload;
	private int _holders = 1;
	private bool _initialized;

	/// <summary>Takes over a function list and initializes the module. The caller holds it once.</summary>
	/// <param name="functions">The address of the module's <c>CK_FUNCTION_LIST</c>.</param>
	/// <param name="packed">Whether structures have no padding.</param>
	/// <param name="gate">Held while the module is initialized, finalized or changes hands.</param>
	/// <param name="unload">Frees the library.</param>
	public SshPkcs11Library(nint functions, bool packed, Lock gate, Action unload)
	{
		_functions = functions;
		_packed = packed;
		_gate = gate;
		_unload = unload;
		Initialize();
	}

	public bool TryHold()
	{
		lock (_gate)
		{
			if (_holders == 0)
			{
				return false;
			}

			_holders++;

			return true;
		}
	}

	public void Release()
	{
		lock (_gate)
		{
			if (--_holders > 0)
			{
				return;
			}

			// A module someone else in the process initialized is theirs to finalize.
			if (_initialized)
			{
				_ = ((delegate* unmanaged[Cdecl]<void*, CULong>)Function(FINALIZE))(null);
			}

			_unload();
		}
	}

	/// <summary>Opens a read only session on the token with a label, or on the only token.</summary>
	public ulong OpenSession(string? tokenLabel)
	{
		ulong result = TryGetSlots(out ulong[] slots);

		// Another holder of the same module may have finalized it.
		if (result == NOT_INITIALIZED)
		{
			Initialize();
			result = TryGetSlots(out slots);
		}

		Check(result, "C_GetSlotList");

		byte[]? wanted = tokenLabel is null ? null : Encoding.UTF8.GetBytes(tokenLabel);
		List<ulong> found = [];

		foreach (ulong slot in slots)
		{
			if (Matches(slot, wanted))
			{
				found.Add(slot);
			}
		}

		if (found.Count != 1)
		{
			throw new SshKeyException(wanted is null
				? $"The module has {found.Count} tokens, so the token to use has to be named."
				: $"The module has {found.Count} tokens with the label '{tokenLabel}'.")
			{
				Failure = SshKeyFailure.DeviceUnavailable,
			};
		}

		CULong session = default;
		Check(
			((delegate* unmanaged[Cdecl]<CULong, CULong, void*, void*, CULong*, CULong>)Function(OPEN_SESSION))(
				Number(found[0]), Number(SERIAL_SESSION), null, null, &session),
			"C_OpenSession");

		return session.Value;
	}

	public void CloseSession(ulong session) => _ = ((delegate* unmanaged[Cdecl]<CULong, CULong>)Function(CLOSE_SESSION))(Number(session));

	/// <summary>Logs the user in. A login the application already has counts.</summary>
	public void Login(ulong session, ReadOnlySpan<byte> pin)
	{
		ulong result;

		fixed (byte* bytes = pin)
		{
			result = ((delegate* unmanaged[Cdecl]<CULong, CULong, byte*, CULong, CULong>)Function(LOGIN))(
				Number(session), Number(USER), bytes, Number((ulong)pin.Length)).Value;
		}

		if (result != USER_ALREADY_LOGGED_IN)
		{
			Check(result, "C_Login");
		}
	}

	/// <summary>Finds the objects that have all the attributes, at most <paramref name="maximum"/> of them.</summary>
	public ulong[] Find(ulong session, int maximum, params ReadOnlySpan<(uint Type, byte[] Value)> attributes)
	{
		int size = AttributeSize();
		int length = attributes.Length * size;

		foreach ((uint _, byte[] value) in attributes)
		{
			length += value.Length;
		}

		byte* template = (byte*)NativeMemory.AllocZeroed((nuint)length);

		try
		{
			byte* values = template + (attributes.Length * size);

			for (int index = 0; index < attributes.Length; index++)
			{
				(uint type, byte[] value) = attributes[index];
				value.CopyTo(new Span<byte>(values, value.Length));
				WriteAttribute(template + (index * size), type, values, (ulong)value.Length);
				values += value.Length;
			}

			Check(
				((delegate* unmanaged[Cdecl]<CULong, byte*, CULong, CULong>)Function(FIND_OBJECTS_INIT))(
					Number(session), template, Number((ulong)attributes.Length)),
				"C_FindObjectsInit");

			CULong* objects = stackalloc CULong[maximum];
			CULong count = default;
			CULong result = ((delegate* unmanaged[Cdecl]<CULong, CULong*, CULong, CULong*, CULong>)Function(FIND_OBJECTS))(
				Number(session), objects, Number((ulong)maximum), &count);
			_ = ((delegate* unmanaged[Cdecl]<CULong, CULong>)Function(FIND_OBJECTS_FINAL))(Number(session));
			Check(result, "C_FindObjects");

			ulong[] found = new ulong[Math.Min((ulong)count.Value, (ulong)maximum)];

			for (int index = 0; index < found.Length; index++)
			{
				found[index] = objects[index].Value;
			}

			return found;
		}
		finally
		{
			NativeMemory.Free(template);
		}
	}

	/// <summary>Reads an attribute of an object, or <see langword="null"/> where it has none that can be read.</summary>
	public byte[]? Attribute(ulong session, ulong handle, uint type)
	{
		delegate* unmanaged[Cdecl]<CULong, CULong, byte*, CULong, CULong> read =
			(delegate* unmanaged[Cdecl]<CULong, CULong, byte*, CULong, CULong>)Function(GET_ATTRIBUTE_VALUE);
		byte* template = stackalloc byte[AttributeSize()];
		WriteAttribute(template, type, null, 0);

		ulong result = read(Number(session), Number(handle), template, Number(1)).Value;

		if (result is ATTRIBUTE_SENSITIVE or ATTRIBUTE_TYPE_INVALID)
		{
			return null;
		}

		Check(result, "C_GetAttributeValue");
		ulong length = AttributeLength(template);

		// All ones says there is no value.
		if (length == ulong.MaxValue || length == uint.MaxValue)
		{
			return null;
		}

		byte[] value = new byte[Bounded(length, MAXIMUM_ATTRIBUTE_LENGTH)];

		fixed (byte* bytes = value)
		{
			WriteAttribute(template, type, bytes, (ulong)value.Length);
			Check(read(Number(session), Number(handle), template, Number(1)), "C_GetAttributeValue");
		}

		return value[..Bounded(AttributeLength(template), value.Length)];
	}

	/// <summary>Signs with a key, in one part.</summary>
	public byte[] Sign(ulong session, ulong key, uint mechanism, ReadOnlySpan<byte> data)
	{
		// CK_MECHANISM: the mechanism, and no parameter.
		byte* chosen = stackalloc byte[AttributeSize()];
		WriteAttribute(chosen, mechanism, null, 0);
		Check(
			((delegate* unmanaged[Cdecl]<CULong, byte*, CULong, CULong>)Function(SIGN_INIT))(Number(session), chosen, Number(key)),
			"C_SignInit");

		delegate* unmanaged[Cdecl]<CULong, byte*, CULong, byte*, CULong*, CULong> sign =
			(delegate* unmanaged[Cdecl]<CULong, byte*, CULong, byte*, CULong*, CULong>)Function(SIGN);

		fixed (byte* input = data)
		{
			// Without a buffer the call gives the length and the signature stays pending.
			CULong length = default;
			Check(sign(Number(session), input, Number((ulong)data.Length), null, &length), "C_Sign");
			byte[] signature = new byte[Bounded(length.Value, MAXIMUM_SIGNATURE_LENGTH)];

			fixed (byte* output = signature)
			{
				Check(sign(Number(session), input, Number((ulong)data.Length), output, &length), "C_Sign");
			}

			return signature[..Bounded(length.Value, signature.Length)];
		}
	}

	private static CULong Number(ulong value) => new(checked((nuint)value));

	// A length the module gives is not trusted beyond what the call can use.
	private static int Bounded(ulong length, int maximum) => length <= (ulong)maximum
		? (int)length
		: throw new SshKeyException($"The module gave a length of {length}, over the limit of {maximum}.") { Failure = SshKeyFailure.LimitExceeded };

	private static void Check(CULong result, string call) => Check(result.Value, call);

	private static void Check(ulong result, string call)
	{
		if (result == OK)
		{
			return;
		}

		throw new SshKeyException($"The module failed {call} with PKCS#11 error 0x{result:X8}.")
		{
			Failure = result switch
			{
				// The token is gone, or the session or the module's state went with it.
				0x30 or 0x31 or 0x32 or 0xB0 or 0xB3 or 0xE0 or 0xE1 or NOT_INITIALIZED => SshKeyFailure.DeviceRemoved,
				0xA0 or 0xA1 or 0xA2 or 0xA3 or 0xA4 => SshKeyFailure.WrongPin,
				_ => SshKeyFailure.Unspecified,
			},
		};
	}

	private void Initialize()
	{
		lock (_gate)
		{
			// CK_C_INITIALIZE_ARGS: four mutex functions, none given, the flags and a reserved pointer.
			int flags = 4 * IntPtr.Size;
			int reserved = Align(flags + sizeof(CULong));
			byte* arguments = stackalloc byte[reserved + IntPtr.Size];
			new Span<byte>(arguments, reserved + IntPtr.Size).Clear();
			Unsafe.WriteUnaligned(arguments + flags, Number(OS_LOCKING_OK));

			ulong result = ((delegate* unmanaged[Cdecl]<void*, CULong>)Function(INITIALIZE))(arguments).Value;

			if (result == ALREADY_INITIALIZED)
			{
				return;
			}

			Check(result, "C_Initialize");
			_initialized = true;
		}
	}

	private ulong TryGetSlots(out ulong[] slots)
	{
		delegate* unmanaged[Cdecl]<byte, CULong*, CULong*, CULong> list =
			(delegate* unmanaged[Cdecl]<byte, CULong*, CULong*, CULong>)Function(GET_SLOT_LIST);
		slots = [];
		CULong count = default;
		ulong result = list(1, null, &count).Value;

		if (result != OK || count.Value == 0)
		{
			return result;
		}

		CULong[] ids = new CULong[Bounded(count.Value, MAXIMUM_SLOTS)];

		fixed (CULong* first = ids)
		{
			result = list(1, first, &count).Value;
		}

		if (result == OK)
		{
			slots = [.. ids.Take(Bounded(count.Value, ids.Length)).Select(static id => (ulong)id.Value)];
		}

		return result;
	}

	// An unnamed token has to be one that has been set up: a module can offer an empty one beside it.
	private bool Matches(ulong slot, byte[]? label)
	{
		byte* information = stackalloc byte[TOKEN_INFO_SIZE];
		ulong result = ((delegate* unmanaged[Cdecl]<CULong, byte*, CULong>)Function(GET_TOKEN_INFO))(Number(slot), information).Value;

		if (result != OK)
		{
			return false;
		}

		if (label is null)
		{
			ulong flags = sizeof(CULong) == sizeof(uint)
				? Unsafe.ReadUnaligned<uint>(information + TOKEN_FLAGS_OFFSET)
				: Unsafe.ReadUnaligned<ulong>(information + TOKEN_FLAGS_OFFSET);

			return (flags & TOKEN_INITIALIZED) != 0;
		}

		// The label is padded with blanks to its full length.
		return new ReadOnlySpan<byte>(information, TOKEN_LABEL_LENGTH).TrimEnd((byte)' ').SequenceEqual(label);
	}

	private void* Function(int index)
	{
		// The list's version takes two bytes, which alignment rounds up to a pointer.
		int first = _packed ? 2 : IntPtr.Size;

		return (void*)Unsafe.ReadUnaligned<nint>((byte*)_functions + first + (index * IntPtr.Size));
	}

	private int Align(int offset) => _packed ? offset : (offset + IntPtr.Size - 1) / IntPtr.Size * IntPtr.Size;

	// CK_ATTRIBUTE and CK_MECHANISM have the same shape: a number, a pointer and a length.
	private int AttributeSize() => Align(Align(sizeof(CULong)) + IntPtr.Size + sizeof(CULong));

	private void WriteAttribute(byte* attribute, uint type, byte* value, ulong length)
	{
		int pointer = Align(sizeof(CULong));
		Unsafe.WriteUnaligned(attribute, Number(type));
		Unsafe.WriteUnaligned(attribute + pointer, (nint)value);
		Unsafe.WriteUnaligned(attribute + pointer + IntPtr.Size, Number(length));
	}

	private ulong AttributeLength(byte* attribute) =>
		Unsafe.ReadUnaligned<CULong>(attribute + Align(sizeof(CULong)) + IntPtr.Size).Value;
}
