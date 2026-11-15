// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Resilience;

/// <summary>
/// The transport factory of a scripted Linux device: it hands out a scripted transport for each connection, counts the connections that were asked for, and can fail the next ones with a given exception.
/// </summary>
/// <param name="name">The name of the factory.</param>
/// <param name="time">The clock of the scripted devices.</param>
internal sealed class ScriptedTransportFactory(string name, ManualTimeProvider time) : IDeviceTransportFactory
{
	private readonly Lock _gate = new();

	private Exception? _nextFailure;

	private int _failuresLeft;

	private readonly List<TimeSpan> _requestTimes = [];

	private int _requests;

	/// <inheritdoc/>
	public string Name => name;

	/// <summary>Gets the time on the clock of the devices at which each connection was asked for, failed ones included, in order.</summary>
	/// <value>One entry for each call to <see cref="CreateAsync"/> so far.</value>
	public IReadOnlyList<TimeSpan> RequestTimes
	{
		get
		{
			lock (_gate)
			{
				return [.. _requestTimes];
			}
		}
	}

	/// <summary>Gets how many connections were asked for, failed ones included.</summary>
	/// <value>The number of calls to <see cref="CreateAsync"/> so far.</value>
	public int Requests
	{
		get
		{
			lock (_gate)
			{
				return _requests;
			}
		}
	}

	/// <summary>Gets or sets what changes the script of each connection, for example the output of a command.</summary>
	/// <value>A callback, or <see langword="null"/> for the plain script.</value>
	public Action<LinuxShellScript>? ConfigureLinux { get; set; }

	/// <summary>Makes the next connections fail.</summary>
	/// <param name="failure">The exception the connection throws.</param>
	/// <param name="times">How many connections fail.</param>
	public void FailNext(Exception failure, int times = 1)
	{
		ArgumentNullException.ThrowIfNull(failure);

		lock (_gate)
		{
			_nextFailure = failure;
			_failuresLeft = times;
		}
	}

	/// <inheritdoc/>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The session that receives the transport owns and disposes it.")]
	public ValueTask<IDeviceTransport> CreateAsync(DeviceTransportRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		cancellationToken.ThrowIfCancellationRequested();

		lock (_gate)
		{
			_requests++;
			_requestTimes.Add(time.Elapsed);
			if (_nextFailure is { } failure)
			{
				if (--_failuresLeft <= 0)
				{
					_nextFailure = null;
				}

				throw failure;
			}
		}

		LinuxShellScript script = new();
		ConfigureLinux?.Invoke(script);
		return ValueTask.FromResult<IDeviceTransport>(script.Attach(time));
	}
}
