// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx.Harness;

/// <summary>
/// A scripted, stateful stand-in for one network device, shared by every fake activity call that names its host.
/// </summary>
/// <remarks>
/// The device keeps a running and a startup configuration as lines. Applying configuration adds each line (a line
/// <c>no X</c> removes <c>X</c>) unless it contains <see cref="REJECT_MARKER"/>, which the device rejects. Every hook may
/// throw (for example a <see cref="NetTillerFailure"/>) to simulate an activity failure; hooks receive the zero-based
/// index of the call, counted per operation.
/// <para>
/// A <see cref="Platform"/> other than <see cref="FakePlatform.Classic"/> gives the device a commit model like the platforms of the same
/// name: lines go to a candidate configuration, only <see cref="CommitCandidate"/> moves them to <see cref="Running"/> (which is what every
/// read shows), the candidate is discarded when the session ends on the platforms that discard it, and the save command exists only where
/// the real platform has one.
/// </para>
/// </remarks>
internal sealed class FakeDevice(string host, FakeFleet fleet)
{
	/// <summary>A line containing this text is rejected by the device when applied.</summary>
	public const string REJECT_MARKER = "REJECT";

	private readonly Lock _gate = new();
	private int _inFlight;
	private int _maxInFlight;
	private int _commitCalls;
	private List<string>? _candidate;
	private List<string>? _pendingCommit;
	private int _pendingReads;
	private FakePlatform _platform;

	/// <summary>Gets the device's host, as named by the connection override.</summary>
	public string Host { get; } = host;

	/// <summary>Gets the running configuration lines.</summary>
	public List<string> Running { get; } = [];

	/// <summary>Gets the startup configuration lines.</summary>
	public List<string> Startup { get; } = [];

	/// <summary>Gets or sets how long each activity call takes, so calls on different devices overlap.</summary>
	public TimeSpan Latency { get; set; }

	/// <summary>Gets or sets the probe script; <see langword="null"/> means the device is reachable.</summary>
	public Func<int, DeviceProbeResultV2>? OnProbe { get; set; }

	/// <summary>
	/// Gets or sets the device type detection script (zero-based call index, request); <see langword="null"/> means the device is reachable and no device
	/// type matches.
	/// </summary>
	public Func<int, DeviceDetectRequestV2, DeviceDetectResultV2>? OnDetect { get; set; }

	/// <summary>Gets or sets the command script (call index, command, output); <see langword="null"/> means the running configuration.</summary>
	public Func<int, string, string>? OnCommand { get; set; }

	/// <summary>
	/// Gets or sets which commands have their output cut at the worker's output limit (the result then carries <c>OutputTruncated</c> and the
	/// output is what is left); <see langword="null"/> means no output is ever cut.
	/// </summary>
	public Func<string, bool>? OutputCut { get; set; }

	/// <summary>Gets or sets the error code a command fails with in a batch; <see langword="null"/> means success.</summary>
	public Func<string, string?>? CommandError { get; set; }

	/// <summary>Gets or sets the configuration read script (call index, source, text); <see langword="null"/> means the stored configuration.</summary>
	public Func<int, DeviceConfigSource, string>? OnGetConfig { get; set; }

	/// <summary>Gets or sets the apply script (call index, lines); return <see langword="null"/> for the default behavior.</summary>
	public Func<int, IReadOnlyList<string>, DeviceConfigResultV2?>? OnSendConfig { get; set; }

	/// <summary>Gets or sets the save script; return <see langword="null"/> for the default behavior.</summary>
	public Func<int, DeviceConfigSaveResultV2?>? OnSaveConfig { get; set; }

	/// <summary>Gets or sets the commit script (zero-based commit index); <see langword="null"/> confirms every commit.</summary>
	public Func<int, FakeCommitResult>? OnCommit { get; set; }

	/// <summary>Gets the read intent of every command call (single or batch) this device received, in order.</summary>
	public List<DeviceCommandIntent> CommandIntents { get; } = [];

	/// <summary>Gets every configuration push request this device received, in order.</summary>
	public List<DeviceConfigRequestV2> ConfigRequests { get; } = [];

	/// <summary>Gets or sets the configuration model of the device.</summary>
	public FakePlatform Platform
	{
		get => _platform;
		set
		{
			_platform = value;
			CommitModel = value != FakePlatform.Classic;
			DiscardsUncommittedOnExit = value is FakePlatform.CiscoXr or FakePlatform.VyOs or FakePlatform.HuaweiVrpV8;
			HasSaveCommand = value is FakePlatform.Classic or FakePlatform.VyOs or FakePlatform.HuaweiVrpV8;
		}
	}

	/// <summary>Gets whether the device applies configuration only when it is committed.</summary>
	public bool CommitModel { get; private set; }

	/// <summary>Gets whether uncommitted lines are lost when the session ends.</summary>
	public bool DiscardsUncommittedOnExit { get; private set; }

	/// <summary>Gets whether the device has a save command.</summary>
	public bool HasSaveCommand { get; private set; } = true;

	/// <summary>
	/// Gets whether the device can read and discard its candidate configuration (<see cref="DeviceConfigOptions.DiscardCandidateOnError"/>): the platforms whose candidate is shared
	/// between sessions (Junos, PAN-OS), like the drivers that supply <c>SupportsCandidateDiscard</c>.
	/// </summary>
	public bool SupportsCandidateDiscard => _platform is FakePlatform.Junos or FakePlatform.PanOs;

	/// <summary>Gets whether the candidate configuration holds no uncommitted change: there is none, or it equals the running configuration.</summary>
	public bool CandidateIsClean
	{
		get
		{
			lock (_gate)
			{
				return _candidate is null || _candidate.SequenceEqual(Running);
			}
		}
	}

	/// <summary>Gets a copy of the candidate configuration, or an empty list when there is none.</summary>
	public IReadOnlyList<string> CandidateLines
	{
		get
		{
			lock (_gate)
			{
				return [.. _candidate ?? []];
			}
		}
	}

	/// <summary>Gets the largest number of activity calls that were running on this device at once.</summary>
	public int MaxInFlight => Volatile.Read(ref _maxInFlight);

	/// <summary>Gets the number of recorded calls of an operation on this device.</summary>
	/// <param name="operation">The operation name, for example <c>Send</c>.</param>
	/// <returns>The number of calls.</returns>
	public int Calls(string operation) => fleet.Count(Host, operation);

	/// <summary>Records a call and simulates its latency.</summary>
	/// <param name="domain">The credential domain of the activity registration that received the call.</param>
	/// <param name="operation">The operation name.</param>
	/// <returns>The zero-based index of this call among calls of the same operation on this device.</returns>
	public async Task<int> BeginAsync(string domain, string operation)
	{
		int index = fleet.Record(domain, Host, operation);
		lock (_gate)
		{
			_inFlight++;
			_maxInFlight = Math.Max(_maxInFlight, _inFlight);
		}

		fleet.ObserveConcurrency(1);
		if (Latency > TimeSpan.Zero)
		{
			await Task.Delay(Latency).ConfigureAwait(false);
		}

		return index;
	}

	/// <summary>Marks a call as finished.</summary>
	public void End()
	{
		lock (_gate)
		{
			_inFlight--;
		}

		fleet.ObserveConcurrency(-1);
	}

	/// <summary>Gets the text of the running or startup configuration.</summary>
	/// <param name="source">Which configuration.</param>
	/// <returns>The lines joined with newlines.</returns>
	public string ConfigText(DeviceConfigSource source)
	{
		lock (_gate)
		{
			return string.Join('\n', source == DeviceConfigSource.Running ? Running : Startup);
		}
	}

	/// <summary>Applies configuration lines with the default model.</summary>
	/// <param name="lines">The lines.</param>
	/// <returns>The rejected line, or <see langword="null"/> when every line was accepted.</returns>
	public string? Apply(IEnumerable<string> lines)
	{
		lock (_gate)
		{
			return ApplyTo(Running, lines);
		}
	}

	/// <summary>Copies the running configuration to the startup configuration.</summary>
	public void Save()
	{
		lock (_gate)
		{
			Startup.Clear();
			Startup.AddRange(Running);
		}
	}

	/// <summary>Opens a configuration session: the candidate starts as a copy of the running configuration, or continues the shared one.</summary>
	public void BeginSession()
	{
		lock (_gate)
		{
			if (DiscardsUncommittedOnExit || _candidate is null)
			{
				_candidate = [.. Running];
			}
		}
	}

	/// <summary>Applies configuration lines to the candidate configuration.</summary>
	/// <param name="lines">The lines.</param>
	/// <returns>The rejected line, or <see langword="null"/> when every line was accepted; the lines before a rejected one stay in the candidate.</returns>
	public string? ApplyToCandidate(IEnumerable<string> lines)
	{
		lock (_gate)
		{
			_candidate ??= [.. Running];
			return ApplyTo(_candidate, lines);
		}
	}

	/// <summary>Discards the uncommitted lines of the shared candidate configuration, like <c>rollback 0</c> on Junos and <c>revert config</c> on PAN-OS: the next session starts from the running configuration.</summary>
	public void DiscardCandidate()
	{
		lock (_gate)
		{
			_candidate = null;
		}
	}

	/// <summary>Ends a configuration session: platforms that discard uncommitted lines lose the candidate.</summary>
	public void EndSession()
	{
		lock (_gate)
		{
			if (DiscardsUncommittedOnExit)
			{
				_candidate = null;
			}
		}
	}

	/// <summary>Gets the zero-based index of the next commit and counts it.</summary>
	/// <returns>The index.</returns>
	public int NextCommitIndex()
	{
		lock (_gate)
		{
			return _commitCalls++;
		}
	}

	/// <summary>Moves the candidate configuration to the running configuration.</summary>
	public void CommitCandidate()
	{
		lock (_gate)
		{
			if (_candidate is not null)
			{
				Running.Clear();
				Running.AddRange(_candidate);
			}
		}
	}

	/// <summary>Schedules the candidate to become the running configuration once a number of configuration reads have finished, like a commit that is still running.</summary>
	/// <param name="reads">The number of <c>Config/Get</c> reads after which the commit lands.</param>
	public void CommitCandidateAfterReads(int reads)
	{
		lock (_gate)
		{
			_pendingCommit = [.. _candidate ?? Running];
			_pendingReads = reads;
		}
	}

	/// <summary>Counts a finished configuration read and lands a scheduled commit when its time has come.</summary>
	public void ObserveRead()
	{
		lock (_gate)
		{
			if (_pendingCommit is not null && --_pendingReads <= 0)
			{
				Running.Clear();
				Running.AddRange(_pendingCommit);
				_pendingCommit = null;
			}
		}
	}

	private static string? ApplyTo(List<string> configuration, IEnumerable<string> lines)
	{
		foreach (string line in lines)
		{
			if (line.Contains(REJECT_MARKER, StringComparison.Ordinal))
			{
				return line;
			}

			if (line.StartsWith("no ", StringComparison.Ordinal))
			{
				_ = configuration.Remove(line[3..]);
			}
			else if (!configuration.Contains(line))
			{
				configuration.Add(line);
			}
		}

		return null;
	}
}
