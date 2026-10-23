// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.TestDoubles;

namespace GoldBull.NetTiller.Acme;

/// <summary>
/// A scripted device that plays the Acme platform on a fake clock, written against the public transport contract only (the doubles of the test kit are not visible to this project).
/// </summary>
/// <remarks>
/// <para>
/// The device has a user mode (<c>acme&gt;</c>), a privileged mode (<c>acme#</c>, after <c>enable</c> and the secret, or from the start for a privileged account) and a configuration mode (<c>acme(cfg)#</c>, after <c>configure</c>
/// from the privileged mode). In the configuration mode a line that
/// starts with <c>bad </c> is rejected with <c>% Error</c>, a line that starts with <c>set </c> takes effect at once, and every other line waits in a block that <c>commit</c> applies and that <c>exit</c> drops. <c>commit</c>
/// takes a comment, a label or a trial time; <c>save</c> asks a question whose answer is a letter. Every command is echoed, except <c>mute</c> in the privileged mode, which answers with the prompt alone. The user mode also
/// takes <c>elevate</c> for <c>enable</c>. A device that opens with a login dialog asks for the tenant, the user name and the password.
/// </para>
/// </remarks>
internal sealed class AcmeDriverDevice : IDeviceTransport
{
	/// <summary>The password the login dialog accepts.</summary>
	internal const string PASSWORD = "login-p4ssword";

	/// <summary>The enable secret the device accepts.</summary>
	internal const string SECRET = "s3cret";

	/// <summary>The most the session may write before the device gives up on it: a driver that answers every question again, without the device ever advancing, fails here instead of looping.</summary>
	private const int MAX_WRITES = 200;

	private static readonly TimeSpan _fuse = TimeSpan.FromHours(6);

	private readonly ManualTimeProvider _time;

	private readonly TimeSpan _fuseDeadline;

	private readonly List<(TimeSpan Due, long Sequence, string Text)> _pending = [];

	private long _sequence;

	private Func<string, string>? _continuation;

	private AcmeMode _mode;

	private LoginStage _stage;

	private int _reasks;

	/// <summary>Initializes a new instance of the <see cref="AcmeDriverDevice"/> class.</summary>
	/// <param name="time">The fake clock the waits of the transport advance.</param>
	/// <param name="loginDialog"><see langword="true"/> to open with the login dialog; <see langword="false"/> for a device whose transport already authenticated.</param>
	/// <param name="privileged"><see langword="true"/> (the default) for an account that lands in the privileged mode; <see langword="false"/> for one that lands in the user mode and has to ask for the privileged mode with the secret.</param>
	/// <param name="banner">The text the device prints before its first prompt, when it has no login dialog.</param>
	internal AcmeDriverDevice(ManualTimeProvider time, bool loginDialog = false, bool privileged = true, string banner = "Welcome")
	{
		ArgumentNullException.ThrowIfNull(time);
		ArgumentNullException.ThrowIfNull(banner);

		_mode = privileged ? AcmeMode.Enable : AcmeMode.User;
		_time = time;
		_fuseDeadline = time.Elapsed + _fuse;
		if (loginDialog)
		{
			_stage = LoginStage.Tenant;
			Emit("Acme CLI\r\nTenant: ");
		}
		else
		{
			_stage = LoginStage.Ready;
			Emit(banner + "\r\n" + Prompt);
		}
	}

	/// <summary>Gets everything the session wrote, in order.</summary>
	internal List<string> Writes { get; } = [];

	/// <summary>Gets the lines that were written in the configuration mode and accepted into the block that a commit applies.</summary>
	internal List<string> Block { get; } = [];

	/// <summary>Gets the lines that took effect: the lines that take effect at once and the lines of the blocks a commit applied.</summary>
	internal List<string> Running { get; } = [];

	/// <summary>Gets the commit lines the device accepted, in order.</summary>
	internal List<string> Commits { get; } = [];

	/// <summary>Gets the lines the device rejected.</summary>
	internal List<string> Rejected { get; } = [];

	/// <summary>Gets the answers the device was given to its save question, in order.</summary>
	internal List<string> SaveAnswers { get; } = [];

	/// <summary>Gets the tenants the login dialog was given, in order.</summary>
	internal List<string> Tenants { get; } = [];

	/// <summary>Gets the user names the login dialog was given, in order.</summary>
	internal List<string> UserNames { get; } = [];

	/// <summary>Gets or sets whether the device asks for the user name again after a wrong password without saying that the login failed.</summary>
	internal bool ReasksSilently { get; set; }

	/// <summary>Gets or sets whether the device never answers a commit (it echoes the line and then says nothing).</summary>
	internal bool HangsOnCommit { get; set; }

	/// <summary>Gets the prompt of the current mode.</summary>
	internal string Prompt => _mode switch
	{
		AcmeMode.User => AcmePlatform.USER_PROMPT,
		AcmeMode.Enable => AcmePlatform.ENABLE_PROMPT,
		_ => AcmePlatform.CONFIG_PROMPT,
	};

	/// <summary>Gets a value indicating whether the device was disposed.</summary>
	internal bool Disposed { get; private set; }

	/// <inheritdoc/>
	public bool IsAlive => !Disposed;

	/// <inheritdoc/>
	public ValueTask WriteAsync(string data, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(data);
		cancellationToken.ThrowIfCancellationRequested();
		ObjectDisposedException.ThrowIf(Disposed, this);
		if (Writes.Count >= MAX_WRITES)
		{
			throw new InvalidOperationException("The session wrote more than the device allows: a loop in the code under test is not terminating.");
		}

		Writes.Add(data);
		Emit(Respond(data.TrimEnd('\r', '\n')));
		return ValueTask.CompletedTask;
	}

	/// <inheritdoc/>
	public string ReadAvailable()
	{
		TimeSpan now = _time.Elapsed;
		List<(TimeSpan Due, long Sequence, string Text)> ready = [.. _pending.Where(item => item.Due <= now).OrderBy(item => item.Due).ThenBy(item => item.Sequence)];
		if (ready.Count == 0)
		{
			return string.Empty;
		}

		_ = _pending.RemoveAll(item => item.Due <= now);
		return string.Concat(ready.Select(static item => item.Text));
	}

	/// <inheritdoc/>
	public ValueTask<bool> WaitForDataAsync(TimeSpan timeout, CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();

		if (_pending.Exists(item => item.Due <= _time.Elapsed))
		{
			return ValueTask.FromResult(true);
		}

		if (!IsAlive)
		{
			return ValueTask.FromResult(false);
		}

		TimeSpan wait = timeout < TimeSpan.Zero ? TimeSpan.FromHours(1) : timeout;
		if (_pending.Count > 0)
		{
			TimeSpan untilNext = _pending.Min(item => item.Due) - _time.Elapsed;
			if (untilNext <= wait)
			{
				Advance(untilNext);
				return ValueTask.FromResult(true);
			}
		}

		Advance(wait);
		return ValueTask.FromResult(false);
	}

	/// <inheritdoc/>
	public ValueTask DisposeAsync()
	{
		Disposed = true;
		return ValueTask.CompletedTask;
	}

	private void Emit(string text) => _pending.Add((_time.Elapsed, _sequence++, text));

	private void Advance(TimeSpan by)
	{
		_time.Advance(by);
		if (_time.Elapsed > _fuseDeadline)
		{
			throw new InvalidOperationException("Fake time ran past the fuse limit: a wait loop in the code under test is not terminating.");
		}
	}

	private string Respond(string line)
	{
		if (_continuation is { } continuation)
		{
			_continuation = null;
			return continuation(line);
		}

		if (_stage != LoginStage.Ready)
		{
			return Login(line);
		}

		if (line.Length == 0)
		{
			return Prompt;
		}

		string echo = line + "\r\n";
		return _mode switch
		{
			AcmeMode.User => InUserMode(line, echo),
			AcmeMode.Enable => InEnableMode(line, echo),
			_ => InConfigMode(line, echo),
		};
	}

	private string Login(string line)
	{
		string echo = line + "\r\n";
		switch (_stage)
		{
			case LoginStage.Tenant:
				Tenants.Add(line);
				_stage = LoginStage.UserName;
				return echo + "Username: ";
			case LoginStage.UserName:
				UserNames.Add(line);
				_stage = LoginStage.Password;
				return echo + "Password: ";
			default:
				if (line == PASSWORD)
				{
					_stage = LoginStage.Ready;
					return "\r\nLast session: never\r\n" + Prompt;
				}

				_stage = LoginStage.UserName;
				if (!ReasksSilently)
				{
					return "\r\nLogin incorrect\r\nUsername: ";
				}

				// A device that keeps asking is cut off after two more rounds, so a driver that answers every round fails instead of looping.
				_reasks++;
				return _reasks > 2 ? "\r\nConnection closed\r\n" : "\r\nUsername: ";
		}
	}

	private string InUserMode(string line, string echo)
	{
		if (line is "enable" or "elevate")
		{
			_continuation = secret => secret == SECRET ? EnterMode(AcmeMode.Enable, "\r\n") : "\r\nAccess denied\r\n" + Prompt;
			return echo + "Password: ";
		}

		return line == AcmePlatform.VERSION_COMMAND ? echo + "Acme CLI 1.0\r\n" + Prompt : echo + Prompt;
	}

	private string InEnableMode(string line, string echo) => line switch
	{
		"configure" => EnterMode(AcmeMode.Config, echo),
		"disable" => EnterMode(AcmeMode.User, echo),
		"mute" => Prompt,
		AcmePlatform.VERSION_COMMAND => echo + "Acme CLI 1.0\r\n" + Prompt,
		_ => echo + Prompt,
	};

	private string InConfigMode(string line, string echo)
	{
		if (line == "exit")
		{
			Block.Clear();
			return EnterMode(AcmeMode.Enable, echo);
		}

		if (line == "save")
		{
			_continuation = answer =>
			{
				SaveAnswers.Add(answer);
				return answer.StartsWith('Y') ? "\r\nsaved\r\n" + Prompt : "\r\nnot saved\r\n" + Prompt;
			};
			return echo + AcmePlatform.SAVE_QUESTION;
		}

		if (line.StartsWith("commit", StringComparison.Ordinal))
		{
			return Commit(line, echo);
		}

		if (line.StartsWith("bad ", StringComparison.Ordinal))
		{
			Rejected.Add(line);
			return echo + "% Error: rejected\r\n" + Prompt;
		}

		(line.StartsWith("set ", StringComparison.Ordinal) ? Running : Block).Add(line);
		return echo + Prompt;
	}

	private string Commit(string line, string echo)
	{
		if (HangsOnCommit)
		{
			return echo;
		}

		Commits.Add(line);
		Running.AddRange(Block);
		Block.Clear();
		return echo + (line.StartsWith("commit trial ", StringComparison.Ordinal) ? "trial commit started\r\n" : "commit complete\r\n") + Prompt;
	}

	private string EnterMode(AcmeMode mode, string echo)
	{
		_mode = mode;
		return echo + Prompt;
	}

	/// <summary>The mode the device is in.</summary>
	private enum AcmeMode
	{
		/// <summary>The user mode.</summary>
		User = 0,

		/// <summary>The privileged mode.</summary>
		Enable = 1,

		/// <summary>The configuration mode.</summary>
		Config = 2,
	}

	/// <summary>How far the login dialog has come.</summary>
	private enum LoginStage
	{
		/// <summary>The device waits for the tenant.</summary>
		Tenant = 0,

		/// <summary>The device waits for the user name.</summary>
		UserName = 1,

		/// <summary>The device waits for the password.</summary>
		Password = 2,

		/// <summary>The login is done.</summary>
		Ready = 3,
	}
}
