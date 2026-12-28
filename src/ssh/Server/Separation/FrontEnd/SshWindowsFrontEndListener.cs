// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.IO.Pipes;
using System.Net;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

using GoldBull.Ssh.Server.Separation.Launch;

using Microsoft.Extensions.Logging;
using Microsoft.Win32.SafeHandles;

namespace GoldBull.Ssh.Server.Separation.FrontEnd;

/// <summary>The feed of a Windows server: a named pipe that only the account of the front end may open.</summary>
/// <remarks>
/// <para>
/// The list of the pipe is the check of who connects: SYSTEM and the server, and the front end with the rights to read and
/// write only, not <c>FILE_CREATE_PIPE_INSTANCE</c>, so it cannot put an instance of its own beside those of the server.
/// The first instance is made with <c>FILE_FLAG_FIRST_PIPE_INSTANCE</c>, so the start fails when somebody else holds the
/// name; one instance always waits, so nobody can take the name while the server runs. Remote clients are refused
/// (<see href="https://learn.microsoft.com/en-us/windows/win32/ipc/named-pipe-security-and-access-rights">named pipe
/// security and access rights</see>).
/// </para>
/// <para>No instance of this pipe is given to another process.</para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
[SupportedOSPlatform("windows")]
[SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "A call that is still under way reads its token; neither has a timer or a wait handle.")]
internal sealed class SshWindowsFrontEndListener : ISshServerListener
{
	/// <summary>The prefix every name of a local pipe has.</summary>
	public const string PREFIX = @"\\.\pipe\";

	// FILE_GENERIC_READ, FILE_WRITE_DATA, FILE_WRITE_EA and FILE_WRITE_ATTRIBUTES, without FILE_APPEND_DATA.
	private const string FRONT_END_RIGHTS = "0x12019b";

	private readonly string _name;
	private readonly string _frontEnd;
	private readonly byte[] _security;
	private readonly int _maximum;
	private readonly ILogger? _logger;
	private readonly CancellationTokenSource _disposed = new();
	private readonly SemaphoreSlim _accepting = new(1, 1);
	private SafePipeHandle? _waiting;
	private int _open;

	public SshWindowsFrontEndListener(string name, SecurityIdentifier frontEnd, int maximum, ILogger? logger)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		ArgumentNullException.ThrowIfNull(frontEnd);
		_name = name;
		_frontEnd = frontEnd.Value;
		_maximum = maximum;
		_logger = logger;

		using WindowsIdentity server = WindowsIdentity.GetCurrent();
		string owner = server.User!.Value;
		RawSecurityDescriptor descriptor = new($"O:{owner}D:P(A;;FA;;;SY)(A;;FA;;;{owner})(A;;{FRONT_END_RIGHTS};;;{_frontEnd})");
		_security = new byte[descriptor.BinaryLength];
		descriptor.GetBinaryForm(_security, 0);
		_waiting = Create(first: true);
	}

	// A pipe has no end point of its own.
	public EndPoint? LocalEndPoint => null;

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Whoever takes the carrier owns it.")]
	public async ValueTask<ISshCarrier> AcceptAsync(CancellationToken cancellationToken = default)
	{
		ObjectDisposedException.ThrowIf(_disposed.IsCancellationRequested, this);
		using CancellationTokenSource either = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _disposed.Token);

		try
		{
			await _accepting.WaitAsync(either.Token).ConfigureAwait(false);
		}
		catch (OperationCanceledException exception) when (_disposed.IsCancellationRequested)
		{
			throw new ObjectDisposedException(nameof(SshWindowsFrontEndListener), exception);
		}

		try
		{
			while (true)
			{
				SafePipeHandle instance = _waiting ??= Create(first: false);

				try
				{
					await ConnectAsync(instance, either.Token).ConfigureAwait(false);
				}
				catch (IOException)
				{
					// A client that left before it was taken; the instance is of no further use.
					instance.Dispose();
					_waiting = null;

					continue;
				}

				// Made before the connected one is given away, so that the name never goes free.
				_waiting = Create(first: false);

				if (Interlocked.Increment(ref _open) > _maximum)
				{
					_ = Interlocked.Decrement(ref _open);
					SshServerLog.FeedLimitReached(_logger, _maximum);
					instance.Dispose();

					continue;
				}

				return new SshFrontEndPipeCarrier(
					new NamedPipeServerStream(PipeDirection.InOut, isAsync: true, isConnected: true, instance),
					_frontEnd,
					() => Interlocked.Decrement(ref _open));
			}
		}
		catch (OperationCanceledException exception) when (_disposed.IsCancellationRequested)
		{
			throw new ObjectDisposedException(nameof(SshWindowsFrontEndListener), exception);
		}
		finally
		{
			_ = _accepting.Release();
		}
	}

	public async ValueTask DisposeAsync()
	{
		if (_disposed.IsCancellationRequested)
		{
			return;
		}

		await _disposed.CancelAsync().ConfigureAwait(false);
		// An accept under way ends first: it uses the waiting instance.
		await _accepting.WaitAsync().ConfigureAwait(false);
		_waiting?.Dispose();
		_waiting = null;
		_ = _accepting.Release();
	}

	private SafePipeHandle Create(bool first)
	{
		GCHandle pin = GCHandle.Alloc(_security, GCHandleType.Pinned);

		try
		{
			SshWindowsSeparationNative.SecurityAttributes attributes = new()
			{
				Length = (uint)Marshal.SizeOf<SshWindowsSeparationNative.SecurityAttributes>(),
				Descriptor = pin.AddrOfPinnedObject(),
			};
			SafePipeHandle pipe = SshWindowsSeparationNative.CreateNamedPipe(
				_name,
				SshWindowsSeparationNative.PIPE_ACCESS_DUPLEX | SshWindowsSeparationNative.FILE_FLAG_OVERLAPPED
					| (first ? SshWindowsSeparationNative.FILE_FLAG_FIRST_PIPE_INSTANCE : 0),
				SshWindowsSeparationNative.PIPE_REJECT_REMOTE_CLIENTS,
				SshWindowsSeparationNative.PIPE_UNLIMITED_INSTANCES,
				65536,
				65536,
				0,
				in attributes);

			if (pipe.IsInvalid)
			{
				int error = Marshal.GetLastPInvokeError();
				pipe.Dispose();

				throw new InvalidOperationException("Could not open the front end feed: " + Marshal.GetPInvokeErrorMessage(error));
			}

			return pipe;
		}
		finally
		{
			pin.Free();
		}
	}

	private static async Task ConnectAsync(SafePipeHandle pipe, CancellationToken cancellationToken)
	{
		using ManualResetEvent done = new(initialState: false);
		nint overlapped = Marshal.AllocHGlobal(Marshal.SizeOf<NativeOverlapped>());

		try
		{
			Marshal.StructureToPtr(new NativeOverlapped { EventHandle = done.SafeWaitHandle.DangerousGetHandle() }, overlapped, fDeleteOld: false);

			if (SshWindowsSeparationNative.ConnectNamedPipe(pipe, overlapped))
			{
				return;
			}

			int error = Marshal.GetLastPInvokeError();

			if (error == SshWindowsSeparationNative.ERROR_PIPE_CONNECTED)
			{
				return;
			}

			if (error != SshWindowsSeparationNative.ERROR_IO_PENDING)
			{
				throw new IOException("Could not wait for a front end: " + Marshal.GetPInvokeErrorMessage(error), error);
			}

			TaskCompletionSource signalled = new(TaskCreationOptions.RunContinuationsAsynchronously);
			RegisteredWaitHandle wait = ThreadPool.RegisterWaitForSingleObject(
				done,
				static (state, _) => ((TaskCompletionSource)state!).TrySetResult(),
				signalled,
				Timeout.Infinite,
				executeOnlyOnce: true);

			try
			{
				// The cancelled wait still ends by the event, after which the overlapped structure is free.
				using CancellationTokenRegistration cancelled = cancellationToken.Register(
					() => _ = SshWindowsSeparationNative.CancelIo(pipe, overlapped));
				await signalled.Task.ConfigureAwait(false);
			}
			finally
			{
				_ = wait.Unregister(waitObject: null);
			}

			if (!SshWindowsSeparationNative.GetOverlappedResult(pipe, overlapped, out _, wait: false))
			{
				int failure = Marshal.GetLastPInvokeError();
				cancellationToken.ThrowIfCancellationRequested();

				throw new IOException("A front end connection failed: " + Marshal.GetPInvokeErrorMessage(failure), failure);
			}
		}
		finally
		{
			Marshal.FreeHGlobal(overlapped);
		}
	}
}
