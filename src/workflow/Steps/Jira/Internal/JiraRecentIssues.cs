// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

namespace GoldBull.Workflow.Steps.Jira.Internal;

/// <summary>Remembers the ids of the issues that this process created for a key, which a search asks Jira to reconcile.</summary>
/// <remarks>
/// The search of Jira can lag behind a new issue. Naming the id in <c>reconcileIssues</c> makes the search see it. This narrows the gap and does
/// not close it: an issue whose creation was not answered, or that another process created, is not known here.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal sealed class JiraRecentIssues
{
	/// <summary>The most ids that one search takes.</summary>
	public const int MAX_IDS = 50;

	private readonly ConcurrentDictionary<string, ConcurrentQueue<long>> _ids = new(StringComparer.Ordinal);

	/// <summary>Remembers a new issue, and forgets the oldest one past the limit.</summary>
	/// <param name="connection">The name of the connection it was created through.</param>
	/// <param name="id">The id of the issue as Jira sent it; one that is no number is not kept.</param>
	public void Add(string connection, string? id)
	{
		if (!long.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out long number))
		{
			return;
		}

		ConcurrentQueue<long> ids = _ids.GetOrAdd(connection, static _ => new ConcurrentQueue<long>());
		ids.Enqueue(number);
		while (ids.Count > MAX_IDS && ids.TryDequeue(out _))
		{
		}
	}

	/// <summary>Gets the ids of the issues created through a connection, the oldest first.</summary>
	/// <param name="connection">The name of the connection.</param>
	/// <returns>At most <see cref="MAX_IDS"/> ids.</returns>
	public IEnumerable<long> Get(string connection)
		=> _ids.TryGetValue(connection, out ConcurrentQueue<long>? ids) ? ids.TakeLast(MAX_IDS) : [];
}
