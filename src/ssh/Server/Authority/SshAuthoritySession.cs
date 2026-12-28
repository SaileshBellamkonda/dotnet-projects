// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Server.Hosting;

namespace GoldBull.Ssh.Server.Authority;

/// <summary>
/// One session as the authority has it: what its requests prepare, the program one of them starts, the recording of it
/// and that program's end. It can move from one connection of the same login to another.
/// </summary>
/// <remarks>Specification: RFC 4254 sections 5.3, 6.5 and 6.10.</remarks>
internal sealed partial class SshAuthoritySession
{
	private readonly Lock _gate = new();

	// What the program reads and writes, where it is not the channel of the request.
	private readonly ISshChannel? _io;

	// The connection the session is under; a hosted session moves to another one.
	private volatile SshServerConnection _host;
	private ISshChannel? _observed;
	private SshRequest? _startedWith;
	private ISshSessionProgram? _program;
	private SshServerRecording? _recording;
	private bool _starting;
	private bool _over;
	private bool _ending;

	public SshAuthoritySession(SshServerConnection host, ISshChannel? io)
	{
		_host = host;
		_io = io;
		User = host.User;
	}

	/// <summary>Gets the login that opened the session.</summary>
	public SshAuthenticatedUser User { get; }

	/// <summary>Gets whether a program has started.</summary>
	public bool HasProgram
	{
		get
		{
			lock (_gate)
			{
				return _program is not null;
			}
		}
	}

	/// <summary>Gets whether nothing of the session runs or can start any more.</summary>
	public bool IsSpent
	{
		get
		{
			lock (_gate)
			{
				return _ending || (_over && _program is null);
			}
		}
	}

	/// <summary>Gets whether the connection the session is under has ended.</summary>
	public bool HasLeftItsConnection => _host.HasEnded;

	/// <summary>Gets the request that started the program.</summary>
	public SshRequest? StartedWith
	{
		get
		{
			lock (_gate)
			{
				return _startedWith;
			}
		}
	}

	/// <summary>Puts the session under another connection, which observes its output from now on.</summary>
	public void MoveTo(SshServerConnection next)
	{
		ISshChannel? observed;

		lock (_gate)
		{
			_host = next;
			observed = _observed;
		}

		if (observed is not null)
		{
			next.Output.Adopt(observed);
		}
	}

	/// <summary>Lets no program start any more.</summary>
	/// <returns><see langword="true"/> when one has started.</returns>
	public bool Seal()
	{
		lock (_gate)
		{
			_over = true;

			return _program is not null;
		}
	}

	/// <summary>Waits for the program to end and records how it did.</summary>
	/// <returns>How it ended; <see langword="null"/> when there is no program or <paramref name="abandoned"/> completed first.</returns>
	public async ValueTask<SshSessionExit?> WaitForExitAsync(Task abandoned)
	{
		// Nothing of a consumer runs before the caller has its task, which it may ask for under a lock.
		await Task.CompletedTask.ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
		ISshSessionProgram? program;
		SshServerRecording? recording;

		lock (_gate)
		{
			program = _program;
			recording = _recording;
		}

		if (program is null)
		{
			return null;
		}

		Task<SshSessionExit> completion = program.Completion;

		if (await Task.WhenAny(completion, abandoned).ConfigureAwait(false) != completion)
		{
			return null;
		}

		SshSessionExit ended = await completion.ConfigureAwait(false);

		// The recording is complete before the client learns that the program ended.
		if (recording is not null)
		{
			await recording.CompleteAsync(ended).ConfigureAwait(false);
		}

		return ended;
	}

	/// <summary>Ends the program, when there is one, and its recording.</summary>
	public async ValueTask EndAsync()
	{
		ISshSessionProgram? program;
		SshServerRecording? recording;

		lock (_gate)
		{
			// At once, so that the place is free before anything is awaited.
			_ending = true;
			program = _program;
			recording = _recording;
		}

		// As for the wait above.
		await Task.CompletedTask.ConfigureAwait(ConfigureAwaitOptions.ForceYielding);

		if (program is null)
		{
			return;
		}

		try
		{
			await EndAsync(program).ConfigureAwait(false);
		}
		finally
		{
			// After the program, so that what it put out while it ended is in the recording.
			if (recording is not null)
			{
				await recording.DisposeAsync().ConfigureAwait(false);
			}
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A program that fails to stop is logged and left.")]
	private async Task EndAsync(ISshSessionProgram program)
	{
		try
		{
			await program.DisposeAsync().ConfigureAwait(false);
		}
		catch (Exception exception)
		{
			SshServerLog.ProgramFailed(_host.Settings.Logger, SshServerTelemetry.ErrorType(exception));
		}
	}

	private ISshSessionProgram? Program()
	{
		lock (_gate)
		{
			return _program;
		}
	}
}
