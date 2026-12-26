// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

using Microsoft.Win32.SafeHandles;

namespace GoldBull.Ssh.Server.Separation.Launch;

/// <summary>Starts a network process with fixed descriptors and nothing else of this process.</summary>
/// <remarks>
/// <para>
/// The new process has <c>/dev/null</c> as its standard streams, one end of a socket pair as descriptor
/// <see cref="CHANNEL"/>, the client's socket, when there is one, as descriptor <see cref="CLIENT"/>, and no further
/// descriptor, however the descriptors of this process are flagged: after the fixed ones are placed, the file action
/// <c>posix_spawn_file_actions_addclosefrom_np</c>, which the C library adds to those of posix_spawn(3) and declares in
/// spawn.h, closes every higher one in the new process. Its environment is built from nothing: diagnostics off, and what the runtime needs to start.
/// </para>
/// <para>
/// All processes are started by two threads that live as long as this process. A process that asks for a signal when its
/// parent dies gets it when the thread that started it ends (prctl(2), PR_SET_PDEATHSIG), and a pool thread may end.
/// </para>
/// <para>
/// One of the two gives up gaining privileges (PR_SET_NO_NEW_PRIVS), which every process it starts has in all its
/// threads: a program of a user that such a process started could not raise its rights. The other keeps them and starts
/// the processes that open sessions of users. Both exist before either gives anything up, so that neither inherits it.
/// </para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
[SupportedOSPlatform("linux")]
internal static class SshNetworkLauncher
{
	public const int CHANNEL = 3;
	public const int CLIENT = 4;

	// Larger than the C library's posix_spawnattr_t, posix_spawn_file_actions_t and sigset_t.
	private const int OPAQUE_SIZE = 1024;

	// Above every target, so that placing one descriptor cannot overwrite the source of a later one.
	private const int FIRST_COPY = 10;

	// The first gives up new privileges, the second keeps them.
	private static readonly Lazy<(BlockingCollection<Action> Restricted, BlockingCollection<Action> Keeping)> Spawners =
		new(static () => (StartSpawner(), StartSpawner()));

	/// <summary>Starts a program.</summary>
	/// <param name="path">The full path of the executable.</param>
	/// <param name="arguments">Its arguments, without the name of the program.</param>
	/// <param name="client">The accepted socket, or <see langword="null"/> for none. The caller keeps its own copy.</param>
	/// <param name="mayGainPrivileges">Whether the programs of the process may raise their rights.</param>
	/// <param name="timeToClose">How long it has to end after its channel ended, when more than the usual.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the process and the channel to it.</returns>
	/// <exception cref="IOException">Thrown when the program cannot be started.</exception>
	public static Task<SshNetworkProcess> StartAsync(
		string path,
		IReadOnlyList<string> arguments,
		Socket? client = null,
		bool mayGainPrivileges = false,
		TimeSpan timeToClose = default) =>
		StartWithDescriptorAsync(path, arguments, client?.SafeHandle, mayGainPrivileges, timeToClose);

	/// <summary>Starts a program whose client descriptor is not a <see cref="Socket"/>.</summary>
	/// <param name="path">The full path of the executable.</param>
	/// <param name="arguments">Its arguments, without the name of the program.</param>
	/// <param name="client">The descriptor of the client, or <see langword="null"/> for none. The caller keeps its own.</param>
	/// <param name="mayGainPrivileges">Whether the programs of the process may raise their rights.</param>
	/// <param name="timeToClose">How long it has to end after its channel ended, when more than the usual.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the process and the channel to it.</returns>
	/// <exception cref="IOException">Thrown when the program cannot be started.</exception>
	public static Task<SshNetworkProcess> StartWithDescriptorAsync(
		string path,
		IReadOnlyList<string> arguments,
		SafeHandle? client,
		bool mayGainPrivileges = false,
		TimeSpan timeToClose = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(path);
		ArgumentNullException.ThrowIfNull(arguments);
		TaskCompletionSource<SshNetworkProcess> started = new(TaskCreationOptions.RunContinuationsAsynchronously);
		(mayGainPrivileges ? Spawners.Value.Keeping : Spawners.Value.Restricted).Add(() =>
		{
			try
			{
				started.SetResult(Start(path, arguments, client, restrict: !mayGainPrivileges, timeToClose));
			}
			catch (Exception exception) when (exception is IOException or SocketException or ObjectDisposedException)
			{
				started.SetException(exception);
			}
		});

		return started.Task;
	}

	/// <summary>Gets the environment of a network process.</summary>
	/// <returns>Each variable as name, equals sign and value.</returns>
	public static IReadOnlyList<string> EnvironmentOfChild()
	{
		// Off: the runtime otherwise opens a socket through which another process can ask it to do things.
		List<string> environment = ["DOTNET_EnableDiagnostics=0"];

		if (RuntimeRoot() is { } root)
		{
			environment.Add("DOTNET_ROOT=" + root);
		}

		if (Environment.GetEnvironmentVariable("DOTNET_SYSTEM_GLOBALIZATION_INVARIANT") is { Length: > 0 } invariant)
		{
			environment.Add("DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=" + invariant);
		}

		return environment;
	}

	/// <summary>Gets where a network process that does not carry its runtime is told to find it.</summary>
	/// <returns>The folder above <c>shared/&lt;framework&gt;/&lt;version&gt;</c>, or <see langword="null"/> when nothing is said.</returns>
	internal static string? RuntimeRoot()
	{
		if (Environment.GetEnvironmentVariable("DOTNET_ROOT") is { Length: > 0 } configured)
		{
			return configured;
		}

		DirectoryInfo? root = new DirectoryInfo(RuntimeEnvironment.GetRuntimeDirectory().TrimEnd('/')).Parent?.Parent?.Parent;

		return root is not null && File.Exists(Path.Combine(root.FullName, "dotnet")) ? root.FullName : null;
	}

	private static BlockingCollection<Action> StartSpawner()
	{
		BlockingCollection<Action> work = [];
		Thread thread = new(() =>
		{
			foreach (Action start in work.GetConsumingEnumerable())
			{
				start();
			}
		})
		{
			IsBackground = true,
			Name = "SSH network process launcher",
		};
		thread.Start();

		return work;
	}

	private static SshNetworkProcess Start(
		string path,
		IReadOnlyList<string> arguments,
		SafeHandle? client,
		bool restrict,
		TimeSpan timeToClose)
	{
		// Of the calling thread, which is the restricted one, and inherited across fork and execve (prctl(2)).
		if (restrict && SshSeparationNative.ProcessControl(SshSeparationNative.PR_SET_NO_NEW_PRIVS, 1, 0, 0, 0) != 0)
		{
			throw Failed("give up new privileges", Marshal.GetLastPInvokeError());
		}

		Span<int> ends = stackalloc int[2];

		if (SshSeparationNative.SocketPair(SshSeparationNative.AF_UNIX, SshSeparationNative.SOCK_STREAM | SshSeparationNative.SOCK_CLOEXEC, 0, ends) != 0)
		{
			throw Failed("open a socket pair", Marshal.GetLastPInvokeError());
		}

		using SafeSocketHandle theirs = new(ends[1], ownsHandle: true);
		NetworkStream? channel = null;

		try
		{
			channel = Wrap(ends[0]);
			SshNetworkProcess process = new(Spawn(path, arguments, theirs, client), channel, timeToClose);
			channel = null;

			return process;
		}
		finally
		{
			channel?.Dispose();
		}
	}

	// The stream owns the socket, which owns the descriptor.
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The returned stream owns the socket and the handle.")]
	private static NetworkStream Wrap(int descriptor)
	{
		SafeSocketHandle handle = new(descriptor, ownsHandle: true);
		Socket? socket = null;

		try
		{
			socket = new Socket(handle);

			return new NetworkStream(socket, ownsSocket: true);
		}
		catch
		{
			socket?.Dispose();
			handle.Dispose();

			throw;
		}
	}

	private static int Spawn(string path, IReadOnlyList<string> arguments, SafeHandle channel, SafeHandle? client)
	{
		nint actions = Marshal.AllocHGlobal(OPAQUE_SIZE);
		nint attributes = Marshal.AllocHGlobal(OPAQUE_SIZE);
		nint signals = Marshal.AllocHGlobal(OPAQUE_SIZE);
		nint[] argumentPointers = Strings([path, .. arguments]);
		nint[] environmentPointers = Strings(EnvironmentOfChild());
		List<int> copies = [];

		try
		{
			Check(SshSeparationNative.InitializeActions(actions), "prepare the process");

			try
			{
				Check(SshSeparationNative.InitializeAttributes(attributes), "prepare the process");

				try
				{
					// A session of its own, and every signal as a new program expects it, not as the runtime left it.
					Check(SshSeparationNative.FullSignalSet(signals), "prepare the process");
					Check(SshSeparationNative.SetDefaultSignals(attributes, signals), "prepare the process");
					Check(SshSeparationNative.EmptySignalSet(signals), "prepare the process");
					Check(SshSeparationNative.SetSignalMask(attributes, signals), "prepare the process");
					Check(
						SshSeparationNative.SetFlags(attributes, SshSeparationNative.POSIX_SPAWN_SETSID | SshSeparationNative.POSIX_SPAWN_SETSIGDEF | SshSeparationNative.POSIX_SPAWN_SETSIGMASK),
						"prepare the process");

					Check(SshSeparationNative.AddOpen(actions, 0, "/dev/null", SshSeparationNative.O_RDONLY, 0), "close the input");
					Check(SshSeparationNative.AddOpen(actions, 1, "/dev/null", SshSeparationNative.O_WRONLY, 0), "close the output");
					Check(SshSeparationNative.AddOpen(actions, 2, "/dev/null", SshSeparationNative.O_WRONLY, 0), "close the errors");
					Place(actions, channel, CHANNEL, copies);

					if (client is not null)
					{
						Place(actions, client, CLIENT, copies);
					}

					// Whatever else this process holds open, inheritable or not.
					Check(SshSeparationNative.AddCloseFrom(actions, client is null ? CHANNEL + 1 : CLIENT + 1), "close the other descriptors");
					Check(SshSeparationNative.AddChangeDirectory(actions, "/"), "set the directory");

					int error = SshSeparationNative.Spawn(out int process, path, actions, attributes, argumentPointers, environmentPointers);

					return error == 0 ? process : throw Failed("start the network process", error);
				}
				finally
				{
					_ = SshSeparationNative.DestroyAttributes(attributes);
				}
			}
			finally
			{
				_ = SshSeparationNative.DestroyActions(actions);
			}
		}
		finally
		{
			copies.ForEach(static copy => _ = SshSeparationNative.Close(copy));
			Free(argumentPointers);
			Free(environmentPointers);
			Marshal.FreeHGlobal(actions);
			Marshal.FreeHGlobal(attributes);
			Marshal.FreeHGlobal(signals);
		}
	}

	// The copy closes on execution; the descriptor that dup2 makes from it at the target does not.
	private static void Place(nint actions, SafeHandle source, int target, List<int> copies)
	{
		int copy = SshSeparationNative.Control(source, SshSeparationNative.F_DUPFD_CLOEXEC, FIRST_COPY);

		if (copy < 0)
		{
			throw Failed("give the process its descriptors", Marshal.GetLastPInvokeError());
		}

		copies.Add(copy);
		Check(SshSeparationNative.AddDuplicate(actions, copy, target), "give the process its descriptors");
	}

	// The system's error number is the HResult.
	private static IOException Failed(string what, int error) =>
		new(string.Create(CultureInfo.InvariantCulture, $"Could not {what}: {Marshal.GetPInvokeErrorMessage(error)}."), error);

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
