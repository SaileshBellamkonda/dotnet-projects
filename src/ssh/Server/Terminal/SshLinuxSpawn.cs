// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;

using Microsoft.Win32.SafeHandles;

namespace GoldBull.Ssh.Server.Terminal;

/// <summary>Starts a program on Linux as the leader of its own session, with no descriptor but its three streams.</summary>
/// <remarks>
/// <para>
/// The layout of struct termios, the indexes of its characters and its flag bits are those of the headers
/// bits/termios-struct.h, bits/termios-c_cc.h, bits/termios-c_iflag.h, bits/termios-c_oflag.h, bits/termios-c_cflag.h and
/// bits/termios-c_lflag.h of the C library; termios(3) and pty(7) describe them.
/// </para>
/// <para>Specification: RFC 4254 sections 6.2 and 8.</para>
/// </remarks>
[SupportedOSPlatform("linux")]
internal static class SshLinuxSpawn
{
	// Larger than the C library's posix_spawnattr_t, posix_spawn_file_actions_t and sigset_t.
	private const int OPAQUE_SIZE = 1024;

	// Larger than struct termios: four flag words, the line discipline, 32 characters and two speeds.
	private const int ATTRIBUTES_SIZE = 128;
	private const int CHARACTERS_OFFSET = 17;

	/// <summary>A program that was started, and the server's ends of its streams.</summary>
	/// <param name="Process">The identifier, which is that of its session and first process group too.</param>
	/// <param name="Input">Where its input is written; the terminal when there is one.</param>
	/// <param name="Output">Where its output is read; the terminal when there is one.</param>
	/// <param name="Errors">Where its errors are read, or <see langword="null"/> with a terminal.</param>
	public sealed record Started(int Process, SafeFileHandle Input, SafeFileHandle Output, SafeFileHandle? Errors);

	public static Started Start(
		string path,
		IReadOnlyList<string> arguments,
		IReadOnlyDictionary<string, string> environment,
		string directory,
		SshTerminalRequest? terminal)
	{
		List<SafeFileHandle> ours = [];
		List<SafeFileHandle> theirs = [];

		try
		{
			string? name = null;

			if (terminal is null)
			{
				(SafeFileHandle inputRead, SafeFileHandle inputWrite) = Pipe(ours, theirs, childReads: true);
				(SafeFileHandle outputRead, SafeFileHandle outputWrite) = Pipe(ours, theirs, childReads: false);
				(SafeFileHandle errorsRead, SafeFileHandle errorsWrite) = Pipe(ours, theirs, childReads: false);
				int process = Spawn(path, arguments, environment, directory, null, [inputRead, outputWrite, errorsWrite]);

				return new Started(process, inputWrite, outputRead, errorsRead);
			}

			SafeFileHandle master = Own(ours, SshLinuxNative.Open("/dev/ptmx", SshLinuxNative.O_RDWR | SshLinuxNative.O_NOCTTY | SshLinuxNative.O_NONBLOCK | SshLinuxNative.O_CLOEXEC), "open a terminal");
			name = Unlock(master);

			// Held until the program runs, which keeps what is set here.
			SafeFileHandle slave = Own(theirs, SshLinuxNative.Open(name, SshLinuxNative.O_RDWR | SshLinuxNative.O_NOCTTY | SshLinuxNative.O_CLOEXEC), "open the terminal's other end");
			Apply(slave, terminal.Modes);
			Resize(master, terminal.Size);
			int leader = Spawn(path, arguments, environment, directory, name, []);

			return new Started(leader, master, master, null);
		}
		catch
		{
			ours.ForEach(static handle => handle.Dispose());

			throw;
		}
		finally
		{
			theirs.ForEach(static handle => handle.Dispose());
		}
	}

	public static void Resize(SafeFileHandle master, SshTerminalSize size)
	{
		SshLinuxNative.WindowSize window = new()
		{
			Columns = (ushort)Math.Min(size.Columns, ushort.MaxValue),
			Rows = (ushort)Math.Min(size.Rows, ushort.MaxValue),
			PixelWidth = (ushort)Math.Min(size.PixelWidth, ushort.MaxValue),
			PixelHeight = (ushort)Math.Min(size.PixelHeight, ushort.MaxValue),
		};
		_ = SshLinuxNative.SetWindowSize(master, SshLinuxNative.TIOCSWINSZ, in window);
	}

	// True when the terminal echoes what is typed.
	public static bool Echoes(SafeFileHandle master)
	{
		Span<byte> attributes = stackalloc byte[ATTRIBUTES_SIZE];

		return SshLinuxNative.GetAttributes(master, attributes) == 0 && (MemoryMarshal.Read<uint>(attributes[12..]) & 0x8) != 0;
	}

	// The modes of the client, over those the system gives a new terminal. Speeds mean nothing on a pseudo-terminal.
	private static void Apply(SafeFileHandle slave, IReadOnlyList<SshTerminalMode> modes)
	{
		Span<byte> attributes = stackalloc byte[ATTRIBUTES_SIZE];

		if (SshLinuxNative.GetAttributes(slave, attributes) != 0)
		{
			throw Failed("read the terminal's modes", Marshal.GetLastPInvokeError());
		}

		Span<uint> flags = MemoryMarshal.Cast<byte, uint>(attributes[..16]);

		foreach ((byte opcode, uint value) in modes)
		{
			if (CharacterIndex(opcode) is int index and >= 0)
			{
				if (value <= byte.MaxValue)
				{
					// 255 means none, which Linux writes as 0.
					attributes[CHARACTERS_OFFSET + index] = value == byte.MaxValue ? (byte)0 : (byte)value;
				}
			}
			else if (opcode is 90 or 91)
			{
				if (value == 1)
				{
					flags[2] = (flags[2] & ~0x30U) | (opcode == 90 ? 0x20U : 0x30U);
				}
			}
			else if (Flag(opcode) is (int word, uint bit) && value <= 1)
			{
				flags[word] = value == 1 ? flags[word] | bit : flags[word] & ~bit;
			}
		}

		if (SshLinuxNative.SetAttributes(slave, 0, attributes) != 0)
		{
			throw Failed("set the terminal's modes", Marshal.GetLastPInvokeError());
		}
	}

	private static int CharacterIndex(byte opcode) => opcode switch
	{
		1 => 0,
		2 => 1,
		3 => 2,
		4 => 3,
		5 => 4,
		6 => 11,
		7 => 16,
		8 => 8,
		9 => 9,
		10 => 10,
		12 => 12,
		13 => 14,
		14 => 15,
		16 => 7,
		18 => 13,
		_ => -1,
	};

	// The word of struct termios (input, output, control, local) and the bit in it.
	private static (int Word, uint Bit)? Flag(byte opcode) => opcode switch
	{
		>= 30 and <= 42 => (0, 0x4U << (opcode - 30)),
		50 => (3, 0x1),
		51 => (3, 0x2),
		52 => (3, 0x4),
		53 => (3, 0x8),
		54 => (3, 0x10),
		55 => (3, 0x20),
		56 => (3, 0x40),
		57 => (3, 0x80),
		58 => (3, 0x100),
		59 => (3, 0x8000),
		60 => (3, 0x200),
		61 => (3, 0x800),
		62 => (3, 0x4000),
		>= 70 and <= 75 => (1, 0x1U << (opcode - 70)),
		92 => (2, 0x100),
		93 => (2, 0x200),
		_ => null,
	};

	private static string Unlock(SafeFileHandle master)
	{
		int descriptor = Number(master);
		Span<byte> name = stackalloc byte[128];

		if (SshLinuxNative.GrantTerminal(descriptor) != 0 || SshLinuxNative.UnlockTerminal(descriptor) != 0
			|| SshLinuxNative.TerminalName(descriptor, name, name.Length) != 0)
		{
			throw Failed("prepare the terminal", Marshal.GetLastPInvokeError());
		}

		return Encoding.UTF8.GetString(name[..name.IndexOf((byte)0)]);
	}

	private static (SafeFileHandle Read, SafeFileHandle Write) Pipe(List<SafeFileHandle> ours, List<SafeFileHandle> theirs, bool childReads)
	{
		Span<int> ends = stackalloc int[2];

		if (SshLinuxNative.Pipe(ends, SshLinuxNative.O_CLOEXEC) != 0)
		{
			throw Failed("open a pipe", Marshal.GetLastPInvokeError());
		}

		SafeFileHandle read = new(ends[0], ownsHandle: true);
		SafeFileHandle write = new(ends[1], ownsHandle: true);
		(childReads ? theirs : ours).Add(read);
		(childReads ? ours : theirs).Add(write);

		// The server's end only: the program gets an ordinary blocking pipe.
		if (SshLinuxNative.Control(childReads ? ends[1] : ends[0], SshLinuxNative.F_SETFL, SshLinuxNative.O_NONBLOCK) != 0)
		{
			throw Failed("set up a pipe", Marshal.GetLastPInvokeError());
		}

		return (read, write);
	}

	private static SafeFileHandle Own(List<SafeFileHandle> owner, int descriptor, string what)
	{
		if (descriptor < 0)
		{
			throw Failed(what, Marshal.GetLastPInvokeError());
		}

		SafeFileHandle handle = new(descriptor, ownsHandle: true);
		owner.Add(handle);

		return handle;
	}

	private static int Number(SafeFileHandle handle) => (int)handle.DangerousGetHandle();

	// The system's error number is the HResult, which the handler logs.
	private static IOException Failed(string what, int error) => new($"Could not {what}: {Marshal.GetPInvokeErrorMessage(error)}.", error);

	// Either the terminal by name, or three descriptors for input, output and errors.
	private static int Spawn(
		string path,
		IReadOnlyList<string> arguments,
		IReadOnlyDictionary<string, string> environment,
		string directory,
		string? terminal,
		IReadOnlyList<SafeFileHandle> streams)
	{
		nint actions = Marshal.AllocHGlobal(OPAQUE_SIZE);
		nint attributes = Marshal.AllocHGlobal(OPAQUE_SIZE);
		nint signals = Marshal.AllocHGlobal(OPAQUE_SIZE);
		nint[] argumentPointers = Strings(arguments);
		nint[] environmentPointers = Strings([.. environment.Select(static pair => pair.Key + "=" + pair.Value)]);
		List<int> copies = [];

		try
		{
			Check(SshLinuxNative.InitializeActions(actions), "prepare the program");
			Check(SshLinuxNative.InitializeAttributes(attributes), "prepare the program");

			try
			{
				// A new session, and every signal as a new program expects it, not as the runtime left it.
				Check(SshLinuxNative.FullSignalSet(signals), "prepare the program");
				Check(SshLinuxNative.SetDefaultSignals(attributes, signals), "prepare the program");
				Check(SshLinuxNative.EmptySignalSet(signals), "prepare the program");
				Check(SshLinuxNative.SetSignalMask(attributes, signals), "prepare the program");
				Check(
					SshLinuxNative.SetFlags(attributes, SshLinuxNative.POSIX_SPAWN_SETSID | SshLinuxNative.POSIX_SPAWN_SETSIGDEF | SshLinuxNative.POSIX_SPAWN_SETSIGMASK),
					"prepare the program");

				if (terminal is not null)
				{
					// The first terminal a new session opens becomes its controlling terminal.
					Check(SshLinuxNative.AddOpen(actions, 0, terminal, SshLinuxNative.O_RDWR, 0), "give the program its terminal");
					Check(SshLinuxNative.AddDuplicate(actions, 0, 1), "give the program its terminal");
					Check(SshLinuxNative.AddDuplicate(actions, 0, 2), "give the program its terminal");
				}
				else
				{
					// Copies above the three targets, so that setting one up cannot overwrite a later source.
					foreach (SafeFileHandle stream in streams)
					{
						int copy = SshLinuxNative.Control(Number(stream), SshLinuxNative.F_DUPFD_CLOEXEC, 3);

						if (copy < 0)
						{
							throw Failed("give the program its streams", Marshal.GetLastPInvokeError());
						}

						copies.Add(copy);
						Check(SshLinuxNative.AddDuplicate(actions, copy, copies.Count - 1), "give the program its streams");
					}
				}

				// Whatever else the server holds open, inheritable or not.
				Check(SshLinuxNative.AddCloseFrom(actions, 3), "close the server's descriptors");
				Check(SshLinuxNative.AddChangeDirectory(actions, directory), "set the directory");

				int error = SshLinuxNative.Spawn(out int process, path, actions, attributes, argumentPointers, environmentPointers);

				return error == 0 ? process : throw Failed($"start {path}", error);
			}
			finally
			{
				_ = SshLinuxNative.DestroyActions(actions);
				_ = SshLinuxNative.DestroyAttributes(attributes);
			}
		}
		finally
		{
			copies.ForEach(static copy => _ = SshLinuxNative.Close(copy));
			Free(argumentPointers);
			Free(environmentPointers);
			Marshal.FreeHGlobal(actions);
			Marshal.FreeHGlobal(attributes);
			Marshal.FreeHGlobal(signals);
		}
	}

	private static void Check(int result, string what)
	{
		if (result != 0)
		{
			throw Failed(what, result);
		}
	}

	// Each text in native memory, and the null pointer that ends the list.
	private static nint[] Strings(IReadOnlyList<string> values)
	{
		nint[] pointers = new nint[values.Count + 1];

		for (int i = 0; i < values.Count; i++)
		{
			pointers[i] = Marshal.StringToCoTaskMemUTF8(values[i]);
		}

		return pointers;
	}

	private static void Free(nint[] pointers)
	{
		foreach (nint pointer in pointers)
		{
			Marshal.FreeCoTaskMem(pointer);
		}
	}
}
