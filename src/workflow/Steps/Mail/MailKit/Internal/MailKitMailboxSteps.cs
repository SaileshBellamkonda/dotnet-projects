// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using MailKit;
using MailKit.Net.Imap;
using MailKit.Search;

using UniqueId = MailKit.UniqueId;

namespace GoldBull.Workflow.Steps.Mail.Internal;

/// <summary>The mailbox steps over IMAP with MailKit.</summary>
/// <param name="connections">The connections of the host.</param>
/// <param name="redactor">Takes the secrets of a connection out of what the server replied.</param>
/// <param name="connector">Opens the signed-in session.</param>
/// <param name="options">The limits of the registration.</param>
/// <param name="logger">The logger of the failures, or <see langword="null"/>.</param>
/// <param name="meterFactory">The meter factory of the host, or <see langword="null"/>.</param>
/// <remarks>Each step has a session of its own, and everything the server may send in it is bounded.</remarks>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the registration.")]
internal sealed partial class MailKitMailboxSteps(
	IConnectionSource connections, IConnectionRedactor redactor, ImapConnector connector, MailKitMailboxOptions options,
	ILogger<MailKitMailboxSteps>? logger, IMeterFactory? meterFactory) : IMailboxSteps
{
	// What a session may send beside the message: the replies to the sign-in and the commands, and the list of a search
	private const int REPLY_BYTES = 4 * 1024 * 1024;

	private const int MAX_CRITERION = 1000;
	private const int MAX_FOLDER = 255;

	private readonly Counter<long> _runs = MeterOf(meterFactory).CreateCounter<long>("step.mailbox.runs");
	private readonly Counter<long> _failures = MeterOf(meterFactory).CreateCounter<long>("step.mailbox.failures");

	/// <inheritdoc/>
	public Task<MailboxSearchResultV1> SearchV1Async(MailboxSearchRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		return RunAsync(
			request.Connection,
			context,
			() =>
			{
				Check(request.Folder);
				foreach (string? criterion in (string?[])[request.From, request.To, request.Subject, request.Text])
				{
					if (criterion is not null && (criterion.Length > MAX_CRITERION || criterion.Any(char.IsControl)))
					{
						throw Refused($"A search text has at most {MAX_CRITERION} characters and no control character.");
					}
				}

				if (request.MaxResults < 1)
				{
					throw Refused("MaxResults has to be positive.");
				}
			},
			request.Folder,
			FolderAccess.ReadOnly,
			(_, folder, token) => SearchAsync(folder, request, token),
			cancellationToken);
	}

	/// <inheritdoc/>
	public Task<MailboxMessageV1> ReadV1Async(MailboxReadRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		return RunAsync(
			request.Connection,
			context,
			() =>
			{
				Check(request.Folder);
				CheckUid(request.Uid, request.UidValidity);
				if (request.MaxBodyCharacters < 1)
				{
					throw Refused("MaxBodyCharacters has to be positive.");
				}
			},
			request.Folder,
			FolderAccess.ReadOnly,
			(_, folder, token) => ReadAsync(folder, request, token),
			cancellationToken);
	}

	private async Task<TResult> RunAsync<TResult>(
		string connectionName,
		StepRunContext? context,
		Action check,
		string folderName,
		FolderAccess access,
		Func<ImapClient, IMailFolder, CancellationToken, Task<TResult>> work,
		CancellationToken cancellationToken)
	{
		TagList tags = new() { { "step.name", context?.StepName } };
		_runs.Add(1, tags);
		List<string> secretForms = [];
		ConnectionDefinition? connection = null;
		using ServerReadLimit limit = new((long)options.MaxMessageBytes + REPLY_BYTES);
		try
		{
			using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
			timeout.CancelAfter(options.Timeout);

			check();
			connection = await connections.GetForStepAsync(connectionName, context?.StepName, timeout.Token).ConfigureAwait(false);
			ImapClient client = await connector.OpenAsync(connection, limit, secretForms, timeout.Token).ConfigureAwait(false);
			await using ConfiguredAsyncDisposable clientScope = client.ConfigureAwait(false);

			IMailFolder folder = await FindAsync(client, folderName, timeout.Token).ConfigureAwait(false);
			_ = await folder.OpenAsync(access, timeout.Token).ConfigureAwait(false);
			TResult result = await work(client, folder, timeout.Token).ConfigureAwait(false);
			await ImapConnector.CloseAsync(client).ConfigureAwait(false);
			return result;
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			throw;
		}
		catch (Exception exception)
		{
			_failures.Add(1, tags);
			StepFailureException failure = await ImapFailure.CreateAsync(exception, limit, redactor, connection, secretForms).ConfigureAwait(false);
			logger?.LogException(failure.Message, failure);
			throw failure;
		}
	}

	// The factory of the host hands out one meter for a name and a version
	private static Meter MeterOf(IMeterFactory? meterFactory)
		=> meterFactory?.Create(WorkflowInfrastructureMeter.Instance.Name, "V1") ?? WorkflowInfrastructureMeter.Instance;

	private static async Task<IMailFolder> FindAsync(ImapClient client, string name, CancellationToken cancellationToken)
	{
		try
		{
			return string.Equals(name, "INBOX", StringComparison.OrdinalIgnoreCase)
				? client.Inbox!
				: await client.GetFolderAsync(name, cancellationToken).ConfigureAwait(false);
		}
		catch (FolderNotFoundException)
		{
			throw Refused($"The mailbox has no folder '{name}'.");
		}
	}

	private async Task<MailboxSearchResultV1> SearchAsync(IMailFolder folder, MailboxSearchRequestV1 request, CancellationToken cancellationToken)
	{
		IList<UniqueId> matches = await folder.SearchAsync(Query(request), cancellationToken).ConfigureAwait(false);

		// A server can name billions of UIDs in a few bytes, more than the count holds
		int count = matches.Count;
		if (count < 0)
		{
			throw Refused("The server named more matches than can be counted.");
		}

		// A server lists a search in ascending order, so the newest are at the end. The list itself is never walked
		int taken = Math.Min(count, Math.Min(request.MaxResults ?? options.MaxSearchResults, options.MaxSearchResults));
		uint[] uids = new uint[taken];
		for (int index = 0; index < taken; index++)
		{
			uids[index] = matches[count - 1 - index].Id;
		}

		Array.Sort(uids, static (first, second) => second.CompareTo(first));
		return new MailboxSearchResultV1(folder.UidValidity, uids, count > taken);
	}

	private async Task<MailboxMessageV1> ReadAsync(IMailFolder folder, MailboxReadRequestV1 request, CancellationToken cancellationToken)
	{
		CheckValidity(folder, request.Uid, request.UidValidity);
		Stream content = await FetchAsync(folder, request.Uid, cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable contentScope = content.ConfigureAwait(false);
		return await MailboxMessageReader.ReadAsync(
			content,
			options.MaxMessageBytes,
			Math.Min(request.MaxBodyCharacters ?? options.MaxBodyCharacters, options.MaxBodyCharacters),
			request.Uid,
			request.UidValidity,
			cancellationToken).ConfigureAwait(false);
	}

	// The start of the message, up to one byte more than is used, which says whether there is more
	private async Task<Stream> FetchAsync(IMailFolder folder, uint uid, CancellationToken cancellationToken)
	{
		try
		{
			return await folder.GetStreamAsync(new UniqueId(uid), 0, options.MaxMessageBytes + 1L, cancellationToken).ConfigureAwait(false);
		}
		catch (MessageNotFoundException)
		{
			throw Refused($"The folder has no message with the UID {uid}.");
		}
	}

	// A UID names a message only together with the UID validity it was found under
	private static void CheckValidity(IMailFolder folder, uint uid, uint uidValidity)
	{
		if (folder.UidValidity != uidValidity)
		{
			throw Refused($"The UID validity of the folder is {folder.UidValidity}, not {uidValidity}: the UID {uid} may name another message now.");
		}
	}

	private static void CheckUid(uint uid, uint uidValidity)
	{
		if (uid == 0 || uidValidity == 0)
		{
			throw Refused("A UID and its UID validity are positive numbers, as a search returns them.");
		}
	}

	private static SearchQuery Query(MailboxSearchRequestV1 request)
	{
		SearchQuery query = SearchQuery.All;
		if (!string.IsNullOrEmpty(request.From))
		{
			query = query.And(SearchQuery.FromContains(request.From));
		}

		if (!string.IsNullOrEmpty(request.To))
		{
			query = query.And(SearchQuery.ToContains(request.To));
		}

		if (!string.IsNullOrEmpty(request.Subject))
		{
			query = query.And(SearchQuery.SubjectContains(request.Subject));
		}

		if (!string.IsNullOrEmpty(request.Text))
		{
			query = query.And(SearchQuery.BodyContains(request.Text));
		}

		if (request.Since is { } since)
		{
			query = query.And(SearchQuery.DeliveredAfter(since.ToDateTime(TimeOnly.MinValue)));
		}

		if (request.Before is { } before)
		{
			query = query.And(SearchQuery.DeliveredBefore(before.ToDateTime(TimeOnly.MinValue)));
		}

		return request.UnseenOnly ? query.And(SearchQuery.NotSeen) : query;
	}

	// '*' and '%' are wildcards where a folder is looked up
	private static void Check(string folder)
	{
		if (string.IsNullOrWhiteSpace(folder) || folder.Length > MAX_FOLDER || folder.Any(static character => char.IsControl(character) || character is '*' or '%'))
		{
			throw Refused($"A folder name has 1 to {MAX_FOLDER} characters and no control character, '*' or '%'.");
		}
	}

	private static StepFailureException Refused(string message) => new(message, (FailureDetails?)null);
}
