// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Store;

/// <summary>
/// Holds the list of active automation rules in memory for a limited time.
/// </summary>
/// <param name="timeProvider">The clock expiry is measured against.</param>
/// <remarks>
/// <para>
/// The cache is local to one instance: a change made through another instance, node or process is not seen here, so
/// those readers serve their cached list until it expires, up to <see cref="TimeToLive"/> (30 minutes) after the change.
/// </para>
/// <para>
/// Every <see cref="Invalidate"/> bumps a version. A load remembers the version it started under and stores its result
/// only if the version is unchanged when it finishes, so a list read before a mutation can never overwrite the
/// invalidation that mutation triggered. The caller that ran the slow load still receives its (older) list.
/// </para>
/// </remarks>
internal sealed class AutomationRuleCache(TimeProvider timeProvider)
{
	/// <summary>
	/// How long a loaded list is served before it is loaded again.
	/// </summary>
	public static readonly TimeSpan TimeToLive = TimeSpan.FromMinutes(30);

	private readonly Lock _gate = new();

	private IReadOnlyList<AutomationRule>? _rules;

	private DateTimeOffset _expiresAtUtc;

	private long _version;

	/// <summary>
	/// Returns the cached list, loading it first when none is cached or the cached one has expired.
	/// </summary>
	/// <param name="load">Loads the current list from its source.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the list of active automation rules.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="load"/> is <see langword="null"/>.</exception>
	public async Task<IReadOnlyList<AutomationRule>> GetOrLoadAsync(
		Func<CancellationToken, Task<IReadOnlyList<AutomationRule>>> load,
		CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(load);

		long versionAtStart;

		lock (_gate)
		{
			if (_rules is not null && timeProvider.GetUtcNow() < _expiresAtUtc)
			{
				return _rules;
			}

			versionAtStart = _version;
		}

		IReadOnlyList<AutomationRule> automationRules = await load(cancellationToken).ConfigureAwait(false);

		lock (_gate)
		{
			if (versionAtStart == _version)
			{
				_rules = automationRules;
				_expiresAtUtc = timeProvider.GetUtcNow() + TimeToLive;
			}
		}

		return automationRules;
	}

	/// <summary>
	/// Discards the cached list, so the next read loads it again, and keeps any load that is still running from storing its result.
	/// </summary>
	public void Invalidate()
	{
		lock (_gate)
		{
			_version++;
			_rules = null;
		}
	}
}
